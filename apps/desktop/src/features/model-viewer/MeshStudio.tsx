/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { NumberDraftInput } from '../../components/NumberDraftInput';
import { createPortal } from 'react-dom';
import { Move, RotateCw, Scaling, CircleDot, Minus, Square, Shapes, ArrowUpFromLine, Scissors, Diamond,
  Paintbrush, PaintBucket, Pipette, Eraser, Pencil, Stamp, Blend, Hand, Waves, Mountain, Bone,
  FlipHorizontal, Wand2, Equal, type LucideIcon } from 'lucide-react';
import { DraftReview, type Desk } from './ModelDesk';
import { TreeGroup } from './ModelTree';
import { ModelInspectorDivider } from './ModelInspectorDivider';
import { ModelToolButton } from './ModelToolButton';
import { cancelled, useModelFailure } from './useModelFailure';
import { VariantColors, type Variant } from './VariantColors';
import { Presets } from './ModelProjects';
import { useEffect, useMemo, useRef, useState } from 'react';
import { replaceCharacter } from './characterSwap';
import { appendBone, rigPlan, skeletonFor, withJoints } from './rigExtensions';
import { cut, refineBrush, charts, inset, remesh, relax, stitch } from './meshWorkshop';
import { accessory, attach, extend, modify, type Modifier } from './meshTools';
import type { Mesh } from 'three';
import { ChevronDown, Undo2, Redo2, Scan, Box, Check, Download, Upload } from 'lucide-react';
import type { ProjectPaths } from '../../bridge/contracts';
import { useLocalization } from '../../localization';
import { useProjectSection } from './ModelEditHistory';
import { conform, fitParts } from './meshProjection';
import { materialImage, previewImage, surface } from './meshMaterials';
import { type ModelProperties, loadTextureSample, loadTextureImage, loadModelTextures, type AssetChange, type ModelTexture, type TextureChange } from './modelTextureBridge';
import { analyzeGround } from './groundAnalysis';
import { bakeSurface, adjust, collectPaintChanges, projectStroke } from './surfacePaint';
import { blankLayer } from './motion';
import { download, loadRig, readSheet } from './motionBridge';
import { MeshLayers } from './MeshLayers';
import { MeshViewport, type Pick } from './MeshViewport';
import { generateLevels, transferLevels } from './meshLevels';
import { diff, verifyMesh, meshChanges, islands, label, loadMesh, readNative, writeNative, meshSchema, issues, resume, span, topology, transform, unwrap, recalculate, xyz,
  compact, type MeshFile, type Shape, type Part } from './mesh';
import { transferRestPose, bakeRig, bakePose, matchParts, sourceParts, exportMesh, importMesh, pixels, replacePart, textureFor } from './meshExchange';
import { captureProjection, restoreProjection, dds, layout, Painting, png, readLayer, type PaintSettings } from './meshPaint';
import { bind, sculpt, inspectUv } from './meshBrush';

type Props = {
  desk:Desk; tree:HTMLDivElement|null;
  inspect?:(tab:'animation'|'materials'|'textures',frame?:number,name?:string)=>void;
  clips?:string[];variants?:Variant[];
  switchVariant?:(id:string)=>void;
  regular?:string; paths:ProjectPaths; properties:ModelProperties|null; model:string; mode:string; clip?:string; textures:TextureChange[]; assets:AssetChange[];
  disabled:boolean; blocked:boolean; onDirty:(d:boolean)=>void; onPaint:(d:boolean)=>void;
  onAsset:(id:string,c:AssetChange|AssetChange[],restore?:boolean,textures?:TextureChange[])=>Promise<boolean>; onStage:(id:string,c:TextureChange|TextureChange[])=>Promise<boolean>;
};
const leaf = (id:string) => id.split('/').at(-1)!;
const buttons = ['vertex','edge','face','island'];
// Do not stringify large vertex or index buffers when the Outliner is open.
function sameValues(a: number[], b: number[]) {
  return a.length === b.length && a.every((value, i) => value === b[i]);
}

function changedShape(a: Shape, b?: Shape) {
  return !b || a.name !== b.name || a.rigid !== b.rigid || !sameValues(a.slots,b.slots)
    || a.parts.length !== b.parts.length || a.vertices.length !== b.vertices.length
    || a.parts.some((p,i) => p.material !== b.parts[i].material || !sameValues(p.indices,b.parts[i].indices))
    || a.vertices.some((v,i) => !sameValues(v,b.vertices[i]));
}

export default function MeshStudio(props: Props) {
  const {t} = useLocalization();
  const [data,setData] = useState<{files:MeshFile[];textures:ModelTexture[]}>();
  const [error,setError] = useState(false);
  const [lod,setLod] = useState(0);
  useProjectSection('lod',()=>lod,setLod);
  useEffect(()=>{
    let live=true;
    Promise.all([loadMesh(props.paths,props.model),loadModelTextures(props.paths,props.model)])
      .then(([mesh,textures])=>{ if(live) setData({...mesh,textures}); }).catch(cause=>{if(live && !cancelled(cause))setError(true);});
    return ()=>{live=false;};
  },[props.model,props.paths]);
  useModelFailure(error ? 'KM-MODEL-MESH-LOAD-FAILED' : null, t('mesh.error'));
  if (!data) return props.mode==='paused'?null:<p role="status">{t(error?'mesh.error':'mesh.loading')}</p>;
  return <Editor key={lod} {...props} data={data} lod={lod} setLod={setLod}/>;
}
type EditorProps = Props & {data:{files:MeshFile[];textures:ModelTexture[]};lod:number;setLod:(n:number)=>void};
function Editor({data,desk,tree,regular,inspect,clips,variants,switchVariant,lod,setLod,mode,paths,model,properties,assets,clip,textures,disabled,blocked,onDirty,onPaint,onStage,onAsset}:EditorProps) {
  const {t}=useLocalization();
  const tr=(k:string)=>t('mesh.'+k);
  const panel=useRef<HTMLFieldSetElement>(null);
  const [search,setSearch]=useState('');
  const [sample,setSample]=useState(false);
  const base=data.files[lod];
  const [packageDraft,setPackageDraft]=useState<{assets:AssetChange[];textures:TextureChange[]}>();
  const saved=assets.find(a=>a.asset===base.id)?.geometry??assets.find(a=>a.asset===base.descriptor?.id)?.geometry;
  const skeleton=skeletonFor(base,properties);
  const stagedRig=assets.find(a=>a.asset===skeleton);
  const initial=useMemo(()=>{try{return withJoints(resume(base,saved),stagedRig);}catch{return null;}},[base,saved,stagedRig]);
  const [sync,setSync]=useState(false);
  const [resolution,setResolution]=useState(48),[chartAngle,setChartAngle]=useState(55);
  const [transfer,setTransfer]=useState<ReturnType<typeof replaceCharacter>>();
  const [generate,setGenerate]=useState(false);
  const [draft,setDraft]=useState<MeshFile>();
  const file=draft??initial??base;
  const back=useRef<MeshFile[]>([]),forward=useRef<MeshFile[]>([]),stroke=useRef<MeshFile|null>(null);
  const [shape,setShape]=useState(0), [part,setPart]=useState(0), [selected,setSelected]=useState<number[]>([]);
  const s=file.shapes[shape]??file.shapes[0], p=s.parts[part]??s.parts[0];
  const [status,setStatus]=useState(''),[busy,setBusy]=useState(false);
  const [selection,setSelection]=useState('face'),[axis,setAxis]=useState(0),[amount,setAmount]=useState(.05);
  const [tool,setTool]=useState('move'),[radius,setRadius]=useState(0),[size,setSize]=useState(10);
  const [strength,setStrength]=useState(35),[mirror,setMirror]=useState(false),[sculptKind,setSculptKind]=useState('inflate');
  const [power,setPower]=useState(2),[protect,setProtect]=useState(false);
  const [adaptive,setAdaptive]=useState(false),[detail,setDetail]=useState(4);
  const previousPoint=useRef<Pick['point']|undefined>(undefined);
  const [gizmo,setGizmo]=useState(false),[local,setLocal]=useState(false),[snap,setSnap]=useState(0);
  const [stack,setStack]=useState<Modifier[]>([]);
  const preview=useMemo(()=>{
    if(!stack.length||mode!=='modeling')return;
    try{
      const shapes=[...file.shapes];
      shapes[shape]=modify(s,part,stack);
      return {...file,shapes};
    }catch{return null;}
  },[file,shape,s,part,stack,mode]);
  const [failure, setFailure] = useState<string | null>(null);
  useModelFailure(mode === 'paused' ? null : failure, tr('error'));
  useModelFailure(!initial ? 'KM-MODEL-MESH-VALIDATION-FAILED'
    : preview === null ? 'KM-MODEL-MESH-PREVIEW-FAILED' : null, tr('error'));
  const [wire,setWire]=useState(false),[isolate,setIsolate]=useState(false),[original,setOriginal]=useState(false);
  const [channel,setChannel]=useState(6),[flat,setFlat]=useState(false);
  const [bone,setBone]=useState(()=>file.joints.find(i=>i>=0)??0),[angle,setAngle]=useState(0);
  const [rename,setRename]=useState(''),[parent,setParent]=useState(-1);
  const [revision,setRevision]=useState(0),[paint,setPaint]=useState<Painting>(),[changed,setChanged]=useState(false);
  const [textureId,setTextureId]=useState('');
  const [brush,setBrush]=useState<PaintSettings>({brush:'brush',color:'#ff934c',second:'#ed478e',width:28,opacity:100,mirror:false,mask:true});
  const [sources,setSources]=useState<Mesh[]>([]),[source,setSource]=useState(0),[fit,setFit]=useState(true);
  const [assigned,setAssigned]=useState<Record<number,number>>({});
  const matches=useMemo(()=>matchParts(file,sources).map((source,i)=>assigned[i]??source),[file,sources,assigned]);
  const [mappingOpen,setMappingOpen]=useState(false);
  const [influence,setInfluence]=useState(50);
  const [extendSkin,setExtendSkin]=useState(false);
  const [weights,setWeights]=useState(false),[turn,setTurn]=useState(0),[format,setFormat]=useState('glb'),[single,setSingle]=useState(false);
  const [key,setKey]=useState<MeshFile>(),[blend,setBlend]=useState(50);
  const [uvChecks,setUvChecks]=useState<{overlap:number[],stretched:number[]}>();
  const isUv=mode==='uv',painting=mode==='paint',rigging=mode==='rigging',expression=mode==='expressions';
  const slot=isUv && s.slots.includes(channel)?channel:6;
  const tex=data.textures.find(a=>a.id===textureId)??textureFor(data.textures,p.material);
  const [projection,setProjection]=useState<Map<string,Painting>>();
  const [stamp,setStamp]=useState<HTMLCanvasElement>();
  const [bakeMap,setBakeMap]=useState('normal'),[destination,setDestination]=useState(-1);
  const [readChannel,setReadChannel]=useState(-1);
  const [hsl,setHsl]=useState([0,0,0]);
  const group=useRef({undo:[] as Painting[][],redo:[] as Painting[][],dirty:new Set<Painting>()});
  const paints=paint&&projection?.get(p.material)===paint?projection:undefined;
  useEffect(()=>{if(!paint){
    setProjection(undefined);setStamp(undefined);
    group.current={undo:[],redo:[],dirty:new Set()};
  }},[paint]);
  useProjectSection('mesh/'+lod,()=>({
    draft,shape,part,selected,brush,key,stack,sculptKind,power,protect,adaptive,detail,packageDraft,textureId,changed,channel,flat,
    sync,generate,mirror,radius,size,strength,local,snap,gizmo,bone,angle,selection,axis,amount,tool,
    bakeMap,destination,readChannel,hsl,weights,
    paint:paint?.snapshot(),projected:paints&&paint?captureProjection(paints,paint):undefined,
    dirtyImages:[...new Set([...group.current.dirty,...group.current.undo.flat()].map(a=>a.texture.id))]
  }),v=>{
    setSync(!!v.sync);setGenerate(!!v.generate);setMirror(!!v.mirror);setRadius(v.radius??0);
    setSize(v.size??10);setStrength(v.strength??35);setLocal(!!v.local);setSnap(v.snap??0);setGizmo(!!v.gizmo);
    setBone(v.bone??0);setAngle(v.angle??0);setSelection(v.selection??'face');setAxis(v.axis??0);
    setAmount(v.amount??.05);setTool(v.tool??'move');setWeights(!!v.weights);
    setBakeMap(v.bakeMap??'normal');setDestination(v.destination??-1);setReadChannel(v.readChannel??-1);
    setHsl(v.hsl??[0,0,0]);
    setAdaptive(!!v.adaptive);setDetail(v.detail??4);
    setStack(v.stack??[]);setSculptKind(v.sculptKind??"inflate");setProtect(!!v.protect);setPower(v.power??2);
    setDraft(v.draft);setShape(v.shape);setPart(v.part);setSelected(v.selected);setBrush(v.brush);setKey(v.key);
    setPackageDraft(v.packageDraft);setTextureId(v.textureId);setChanged(v.changed);setChannel(v.channel);setFlat(v.flat);
    const restored=v.paint&&Painting.restore(v.paint);
    setPaint(restored);
    const projected=v.projected&&restored?restoreProjection(v.projected,restored):undefined;
    setProjection(projected);
    const dirty=[...projected?.values()??[]].filter(a=>v.dirtyImages?.includes(a.texture.id)??v.changed);
    group.current={dirty:new Set(dirty),undo:[],redo:[]};
    onDirty(!!v.draft||!!v.stack?.length);
    onPaint(v.changed);
    back.current=[];forward.current=[];
  },useMemo(()=>draft||changed||stack.length?{draft,revision,stack,sync,generate}:undefined,
    [draft,revision,changed,stack,sync,generate]));
  const colorMap=(a:ModelTexture)=>/_(alb|col|lyc|albedo|diffuse)(?:[._]|$)/i.test(a.id);
  const joint=file.joints.indexOf(bone);
  const pose=useMemo(()=>new Map<number,number>(angle&&(rigging||expression)?[[bone,angle]]:[]),[angle,bone,rigging,expression]);
  const plan=useMemo(()=>{
    try{return rigPlan(base,file,properties,packageDraft?.assets??assets);}catch{return null;}
  },[base,file,properties,packageDraft,assets]);
  const edits=useMemo(()=>{
    if(!draft)return saved;
    if(plan===null)return null;
    const patch=diff(base,plan?.plain??draft);
    return plan&&patch?JSON.stringify({...JSON.parse(patch),rig:plan.change.asset,extensions:plan.extensions}):patch;
  },[base,draft,plan,saved]);
  const reviewing = !!desk.panel;
  const changedShapes = useMemo(() => {
    const ids = new Set<number>();
    if (reviewing && draft && initial) {
      draft.shapes.forEach((item,i) => { if (changedShape(item, initial.shapes[i])) ids.add(i); });
    }
    return ids;
  }, [reviewing,draft,initial]);
  const changedBones = useMemo(() => {
    const ids = new Set<number>();
    if (reviewing && draft && initial) {
      draft.bones.forEach((item,i) => {
        if (JSON.stringify(item) !== JSON.stringify(initial.bones[i])) ids.add(i);
      });
    }
    return ids;
  }, [reviewing,draft,initial]);
  // Rig edits, multi-file imports and generated levels share dependencies.
  const independent = initial && !plan && edits && !packageDraft && !sync && !generate && !key
    && !stack.length && !changedBones.size && file.shapes.length === initial.shapes.length
    && file.bones.length === initial.bones.length && sameValues(file.joints,initial.joints);
  function revertShape(index: number) {
    if (!independent || !initial || locked || changed || original) return;
    commit({...file, shapes:file.shapes.map((item,i) => i === index ? initial.shapes[i] : item)});
    if (index === shape) choose(index,0);
  }
  const [samples,setSamples]=useState<ModelTexture[]>([]);
  useEffect(()=>{
    let live=true;
    const changed=data.textures.filter(image=>textures.some(c=>c.texture===image.id && c.changes.length));
    if (!changed.length) {setSamples([]);return;}
    void Promise.all(changed.map(async image=>{
      const rules=textures.find(c=>c.texture===image.id)!.changes;
      return {...image,...await loadTextureSample(paths,model,image,rules)};
    })).then(values=>{if(live)setSamples(values);}).catch(cause=>{
      if (live && !cancelled(cause)) { setStatus('error'); setFailure('KM-MODEL-MESH-PREVIEW-FAILED'); }
    });
    return ()=>{live=false;};
  },[data.textures,paths,model,textures]);
  const maps=useMemo(()=>{
    const result=new Map<string,HTMLCanvasElement>();
    const images=data.textures.map(a=>samples.find(b=>a.id===b.id)??a);
    for(const a of file.shapes)for(const {material} of a.parts) {
      if(result.has(material)) continue;
      const recipe=surface(material,images,properties,assets);
      if(painting&&paints?.has(material)){result.set(material,paints.get(material)!.image);continue;}
      if(painting && p.material===material && tex) {
        const preview=images.find(t=>t.id===tex.id)??tex;
        result.set(material,paint?.texture.id===tex.id?paint.image:pixels(preview.thumbnailWidth,preview.thumbnailHeight,preview.pixels));
      } else if(recipe.base) {
        result.set(material,previewImage(recipe)!);
      }
    }
    return result;
  },[base,paint,paints,tex,p.material,painting,data.textures,file.shapes.map(a=>a.parts.map(p=>p.material).join("/")).join("|"),samples,properties,assets]);
  const report=useMemo(()=>mode==='validation'?issues(file,base):[],[file,base,mode]);
  const selectionIds=useMemo(()=>Array.from(new Set(p.indices)),[p]);
  const measure=useMemo(()=>span(s.vertices),[s]);
  const activeBone=file.bones[bone];
  const locked=busy||disabled||!initial;
  const partList=file.shapes.flatMap((a,i)=>a.parts.map((b,j)=>({id:i+'/'+j,name:label(a)+' / '+b.material+(a.parts.length>1?' '+(j+1):'')})));
  const showOriginal=original && !!initial;
  const visible=showOriginal?initial!:preview??file;
  useEffect(()=>onDirty(!!draft||!!stack.length),[draft,stack.length,onDirty]);
  useEffect(()=>onPaint(changed),[changed,onPaint]);
  useEffect(()=>{setOriginal(false);setStatus('');setFailure(null);setAngle(0);},[mode]);
  useEffect(()=>{setRename(activeBone?.name??'');setParent(activeBone?.parent??-1);},[bone,activeBone?.name,activeBone?.parent]);
  useEffect(()=>{setUvChecks(undefined);},[s,p,slot]);
  function choose(i:number,j:number,ids:number[]=[]) {
    setStack([]);setShape(i);setPart(j);setSelected(ids);setTextureId('');setChannel(6);setPaint(undefined);
  }
  async function run(action:()=>void|Promise<void>, code = 'KM-MODEL-MESH-EDIT-FAILED') {
    if(locked)return;
    setBusy(true);setStatus('');setFailure(null);
    try{await action();}catch(e){
      if (cancelled(e)) return;
      setFailure(code);
      setStatus(e instanceof Error && ['joint','seam','size','external','dds'].includes(e.message)?e.message+'Error':'error');}
    finally{setBusy(false);}
  }
  function commit(next:MeshFile) {
    const cap=Math.min(16,Math.max(1,Math.floor(400000/next.shapes.reduce((n,a)=>n+a.vertices.length,0))));
    back.current=[...back.current,file].slice(-cap);forward.current=[];
    setDraft(next);setOriginal(false);setStatus('');setFailure(null);
  }
  function edit(operation:(a:Shape,b:Part,f:MeshFile)=>void,clear=false) {
    void run(()=>{
      const next=structuredClone(file);
      operation(next.shapes[shape],next.shapes[shape].parts[part],next);
      commit(next);
      if(clear)setSelected([]);
    });
  }
  function history(redo:boolean) {
    if(painting && paint) {
      if(paints){
        const g=group.current,list=(redo?g.redo:g.undo).pop();
        if(list){
          list.forEach(a=>a.undo(redo)); (redo?g.undo:g.redo).push(list);
          setChanged(g.undo.length>0 || g.dirty.size>0);
          setRevision(v=>v+1);
        }
        return;
      }
      paint.undo(redo);setRevision(r=>r+1);return;
    }
    const next=(redo?forward:back).current.pop();
    if(!next)return;
    (redo?back:forward).current.push(file);
    setDraft(next===initial?undefined:next);setOriginal(false);setAngle(0);setBone(0);choose(0,0);
  }
  useEffect(()=>{
    if(mode==='paused')return;
    function shortcut(e:KeyboardEvent){
      if(locked||(!e.ctrlKey&&!e.metaKey)||!['z','y'].includes(e.key.toLowerCase())||
        (e.target instanceof Element&&e.target.closest('input,textarea,[contenteditable=true]')))return;
      e.preventDefault();history(e.shiftKey||e.key.toLowerCase()==='y');
    }
    window.addEventListener('keydown',shortcut);
    return ()=>window.removeEventListener('keydown',shortcut);
  });
  function finish(){
    setSample(false);
    if(paint)paint.last=undefined;
    stroke.current=null;previousPoint.current=undefined;
  }
  function pick(hit:Pick) {
    if(locked||original||pose.size||preview)return;
    const a=file.shapes[hit.shape],b=a.parts[hit.part];
    if(painting){
      if(sample)hit={...hit,sample:true};
      if(paints&&!hit.sample){
        if(!hit.start)return;
        const list=projectStroke(file,hit,paints,brush,stamp);
        if(list.length){
          const g=group.current;
          g.undo.push(list);g.redo=[];
          // Keep only complete undo groups within every texture's history limit.
          for(const a of list)while(g.undo.filter(b=>b.includes(a)).length>a.history.length)
            g.undo.shift()!.forEach(item=>g.dirty.add(item));
          setChanged(true);setRevision(v=>v+1);
        }
        return;
      }
      if(!paint||hit.shape!==shape||hit.part!==part)return;
      const sampled=paint.dab(hit.uv.x,1-hit.uv.y,brush,hit.sample);
      if(sampled)setBrush({...brush,color:sampled});
      else if(paint.last){setChanged(true);setRevision(r=>r+1);}
      return;
    }
    if(mode==='sculpt'||rigging) {
      if(hit.shape!==shape||hit.part!==part||rigging&&(!s.slots.includes(8)||joint<0))return;
      if(!stroke.current) {
        stroke.current=structuredClone(file);
        commit(stroke.current);
      }
      const target=stroke.current.shapes[shape];
      const mask=!rigging&&protect?new Set(selected):undefined;
      const reach=measure*size/100,pressure=hit.pressure??1;
      if(!rigging&&adaptive&&pressure>0&&strength!==0&&!hit.add)
        refineBrush(target,target.parts[part],hit.point,reach,detail,mirror,mask);
      sculpt(target,target.parts[part],hit.point,reach,strength*pressure/100,rigging?'weights':hit.add?'smooth':sculptKind,
        mirror,joint,mask,rigging?2:power,hit.point.clone().sub(previousPoint.current??hit.point));
      previousPoint.current=hit.point;
      setDraft({...stroke.current});return;
    }
    const distance=(i:number)=>isUv?Math.hypot(a.vertices[i][slot]-hit.uv.x,a.vertices[i][slot+1]-hit.uv.y):xyz(a.vertices[i]).distanceTo(hit.point);
    const face=[...hit.triangle].sort((i,j)=>distance(i)-distance(j));
    const ids=selection==='island'?islands(b).find(ids=>ids.includes(face[0]))??[]:face.slice(0,buttons.indexOf(selection)+1);
    if(hit.shape!==shape||hit.part!==part)choose(hit.shape,hit.part,ids);
    else setSelected(hit.add?[...new Set([...selected,...ids])]:ids);
  }
  async function full(image:ModelTexture){
    const rules=textures.find(c=>c.texture===image.id)?.changes??[];
    const raw=await loadTextureImage(paths,model,image,rules);
    if(raw.width!==image.width||raw.height!==image.height||raw.sourceHash!==image.sourceHash)throw Error('size');
    return raw;
  }
  async function startProjection(active:Painting){
    const all=new Map<string,Painting>();
    const cache=new Map([[active.texture.id,active]]);
    let budget=24000000-active.image.width*active.image.height;
    for(const shape of file.shapes)for(const {material} of shape.parts){
      if(all.has(material))continue;
      const target=material===p.material?active.texture:textureFor(data.textures,material);
      if(!target?.editable||!colorMap(target))continue;
      if(!cache.has(target.id)){
        budget-=target.width*target.height;
        if(budget<0)throw Error('size');
        const raw=await full(target);
        cache.set(target.id,Painting.fromPixels(target,raw.pixels,pixels(1,1)));
      }
      all.set(material,cache.get(target.id)!);
    }
    group.current={undo:[],redo:[],dirty:new Set()};
    setBrush({...brush,brush:'brush'});setFlat(false);setProjection(all);
  }
  async function applyColor(active:Painting,sourceId?:string){
    let src=active.image;
    if(sourceId){
      const other=textureFor(await loadModelTextures(paths,sourceId),p.material);
      if(!other||!colorMap(other)||other.width!==src.width||other.height!==src.height)throw Error('size');
      const raw=await loadTextureImage(paths,sourceId,other,[]);
      if(raw.sourceHash!==other.sourceHash)throw Error();
      src=Painting.fromPixels(other,raw.pixels,pixels(1,1)).image;
    }
    active.index=active.layers.push(pixels(src.width,src.height))-1;
    active.record();active.layers[active.index]=adjust(src,hsl[0],hsl[1],hsl[2]);
    active.render();setChanged(true);setRevision(v=>v+1);
  }
  async function save(){
    if(painting && paint){
      const {dirty,undo}=group.current;
      const batch=await collectPaintChanges(paints?[...dirty,...undo.flat()]:[paint]);
      if(!batch.length||!await onStage(model,batch.length===1?batch[0]:batch))throw Error();
      setChanged(false);setPaint(undefined);
    }else if(edits){
      await verifyOutput(bundleChanges());
      const current=activeChanges();
      const levels=linkedLevels();
      if(packageDraft){
        const combined=new Map(packageDraft.assets.map(a=>[a.asset,a]));
        for(const c of [...current,...levels])combined.set(c.asset,{...c,changes:combined.get(c.asset)?.changes??[]});
        if(!await onAsset(model,[...combined.values()],false,packageDraft.textures))throw Error();
        setPackageDraft(undefined);
      }else if(!await onAsset(model,levels.length||current.length>1?[...current,...levels]:current[0]))throw Error();
      setDraft(undefined);setGenerate(false);back.current=[];forward.current=[];
    }
    setStatus('staged');
  }
  const stem=leaf(base.id).replace(/\.[^.]+$/,'');
  const [checks,setChecks]=useState<{title:string;go?:()=>void}[]>([]);
  useEffect(()=>setChecks([]),[file,assets,textures,clip,properties,sync,generate]);
  function linkedLevels(){
    if(generate){
      const changes=generateLevels(plan?.plain??file,data.files,assets);
      if(plan)for(const c of changes)if(c.geometry)c.geometry=JSON.stringify({
        ...JSON.parse(c.geometry),rig:plan.change.asset,extensions:plan.extensions
      });
      return changes;
    }
    if(!sync||!draft)return [];
    if(!initial)throw Error('lod');
    const levels=transferLevels(base,initial,file,data.files,assets);
    if(levels.length!==data.files.length-1)throw Error('lod');
    return levels;
  }
  const [restCount,setRestCount]=useState(0);
  function activeChanges(){
    const source=packageDraft?.assets??assets;
    const result=edits?meshChanges(base,edits,source):[];
    if(plan){
      const i=result.findIndex(c=>c.asset===plan.change.asset);
      if(i>=0)result[i].structure=plan.change.structure;
      else{
        const patch=edits&&JSON.parse(edits);
        if(patch&&!patch.topology&&!patch.edits.length)result.length=0;
        result.push(plan.change);
      }
    }
    return result;
  }
  function bundleChanges(){
    const changes=new Map((packageDraft?.assets??assets).map(c=>[c.asset,c]));
    for(const c of [...activeChanges(),...linkedLevels()])changes.set(c.asset,c);
    return [...changes.values()];
  }
  const scan=useRef(0);
  const [progress,setProgress]=useState('');
  useEffect(()=>()=>{scan.current++;},[file,assets,model,mode]);
  async function review(all:boolean){
    const id=++scan.current;
    const stopped=()=>scan.current!==id;
    const names=all?[...new Set(clips)]:variants?.map(v=>v.id)??[];
    const results:typeof checks=[];
    try{
      for(const [i,name] of names.entries()){
        if(stopped())return;
        setProgress((i+1)+' / '+names.length);
        try{
          if(all){
            const rig=await loadRig(paths,model,name);
            const sheet=readSheet(assets.find(a=>a.asset===rig.id))??{layers:[],markers:[]};
            const stats=await analyzeGround(rig,sheet,base,file,stopped);
            if(!stats||stopped())return;
            const key=(['added','slide','hover'] as const).slice().sort((a,b)=>stats[b].amount-stats[a].amount)[0];
            const {amount,frame}=stats[key];
            results.push({title:name+' · '+t('motion.ground.'+key)+' '+amount.toFixed(2)+'% · '+frame,
              go:()=>inspect?.('animation',frame,name)});
          }else{
            const variant=variants![i];
            const images=name===model?data.textures:await loadModelTextures(paths,name);
            const shared=images.filter(a=>data.textures.some(b=>b.id===a.id)).length;
            const label=[variant.formLabel,t('modelViewer.variant',{form:variant.form,gender:variant.gender}),
              variant.shiny?t('modelViewer.shiny'):''].filter(Boolean).join(' · ');
            results.push({title:label+' · '+tr('shared')+' '+shared+' / '+images.length,
              go:name!==model&&switchVariant?()=>switchVariant(name):undefined});
          }
        }catch(cause){
          if(stopped() || cancelled(cause))return;
          setFailure(all ? 'KM-MODEL-MOTION-LOAD-FAILED' : 'KM-MODEL-TEXTURE-LOAD-FAILED');
          results.push({title:name+' · '+tr('error')});
        }
        if(!stopped())setChecks([...results]);
      }
    }finally{setProgress('');}
  }
  async function validate(){
    const flagIssue = () => setFailure('KM-MODEL-MESH-VALIDATION-FAILED');
    const results:typeof checks=[];
    const add=(title:string,go?:()=>void)=>results.push({title,go});
    let bundle:AssetChange[]|undefined;
    try{if(edits!==null)bundle=bundleChanges();}catch{flagIssue();add(t('tools.sync')+' · '+tr('error'));}
    for(const [i,a] of data.files.entries()){
      try{
        const next=a===base?file:resume(a,(bundle??assets).find(v=>v.asset===a.id)?.geometry??(bundle??assets).find(v=>v.asset===a.descriptor?.id)?.geometry);
        const count=issues(next,a).length;
        const invalid=next.joints.some(b=>b>=next.bones.length)||
          next.bones.some((bone,n)=>bone.parent< -1||bone.parent>=next.bones.length||bone.parent===n);
        if (invalid || count) flagIssue();
        add(leaf(a.id)+' · '+(invalid?tr('jointError'):count?tr('validation')+' '+count:'✓'),
          i!==lod&&!draft?()=>setLod(i):undefined);
      }catch{flagIssue();add(leaf(a.id)+' · '+tr('error'));}
    }
    const memory=data.textures.reduce((sum,a)=>sum+a.width*a.height*4,0);
    add(tr('estimate')+' · '+(memory/1048576).toFixed(1)+' MiB');
    const invalidImages=data.textures.filter(a=>{
      try{return atob(a.pixels).length!==a.thumbnailWidth*a.thumbnailHeight*4;}catch{return true;}
    });
    if (invalidImages.length) flagIssue();
    add(t('modelWorkspace.textures')+' · '+data.textures.length+' · '+(invalidImages.length?tr('error')+' '+invalidImages.length:'✓'),()=>inspect?.('textures'));
    const known=new Set(properties?.materials.flatMap(a=>a.fields.map(f=>f.material)));
    const used=new Set(file.shapes.flatMap(s=>s.parts.map(p=>p.material)));
    const available=[...used].filter(name=>known.has(name)).length;
    add(t('modelWorkspace.materials')+' · '+available+' / '+used.size,()=>inspect?.('materials'));
    for(const change of textures){
      const target=data.textures.find(t=>t.id===change.texture);
      if (!target?.editable || target.sourceHash !== change.sourceHash) flagIssue();
      add(leaf(change.texture)+' · '+(target?.editable&&target.sourceHash===change.sourceHash?'✓':tr('error')),()=>inspect?.('textures'));
    }
    for(const change of assets.filter(a=>a.changes.length)){
      const target=properties?.materials.find(a=>a.id===change.asset);
      const ok=target?.sourceHash===change.sourceHash&&change.changes.every(c=>target.fields.some(f=>f.key===c.key&&f.editable&&f.values.length===c.values.length));
      if (!ok) flagIssue();
      add(leaf(change.asset)+' · '+(ok?'✓':tr('error')),()=>inspect?.('materials'));
    }
    if(clip){
      try{
        const rig=await loadRig(paths,model,clip);
        const sheet=readSheet(assets.find(a=>a.asset===rig.id))??{layers:[],markers:[]};
        const ground=await analyzeGround(rig,sheet,base,file);
        if(!ground)throw Error();
        for(const key of ['added','slide','hover'] as const){
          const {amount,frame}=ground[key];
          add(t('motion.ground.'+key)+' · '+amount.toFixed(2)+'% · '+frame,()=>inspect?.('animation',frame));
        }
      }catch(cause){if(cancelled(cause))return;flagIssue();add(clip+' · '+tr('error'),()=>inspect?.('animation'));}
    }
    try{
      if(!bundle)throw Error();
      await verifyOutput(bundle);
      add(tr('bundle')+' ✓');
    }catch(cause){if(cancelled(cause))return;flagIssue();add(tr('bundle')+' · '+tr('error'));}
    setChecks(results);
  }
  async function verifyOutput(changes:AssetChange[]){
    const output=await writeNative(paths,model,base.id,true,changes,packageDraft?.textures??textures);
    const reopened=await readNative(paths,model,base,new File([output],'check.zip'),undefined,files=>{
      for(const other of data.files){
        const geometry=changes.find(c=>c.asset===other.id)?.geometry;
        if(other===base||!geometry)continue;
        const actual=files.find(f=>f.id===other.id);
        if(!actual)throw Error('lod');
        verifyMesh(other,resume(other,geometry),actual);
      }
    });
    verifyMesh(base,plan?.plain??file,reopened);
    return output;
  }
  async function native(bundle:boolean) {
    const changes=bundleChanges();
    const verified=await verifyOutput(changes);
    download(bundle?stem+'.zip':leaf(base.id),bundle?verified:await writeNative(paths,model,base.id,false,changes,packageDraft?.textures??textures));
  }
  async function output(){
    const out=structuredClone(file);
    if(single) out.shapes=[{...s,parts:[p]}];
    const images=new Map<string,HTMLCanvasElement>();
    const cache=new Map<string,ReturnType<typeof full>>();
    function image(tex:ModelTexture){
      if(!cache.has(tex.id))cache.set(tex.id,full(tex));
      return cache.get(tex.id)!;
    }
    if(['glb','gltf'].includes(format)) for(const a of out.shapes)for(const b of a.parts) {
      if(images.has(b.material))continue;
      const recipe=surface(b.material,data.textures,properties,assets);
      if(!recipe.base)continue;
      images.set(b.material,materialImage(recipe,await image(recipe.base),recipe.mask&&await image(recipe.mask)));
    }
    const rig=clip && ['glb','gltf','fbx'].includes(format)?await loadRig(paths,model,clip):undefined;
    if(format==='fbx'&&!rig)throw Error();
    const animation=rig?{rig,sheet:readSheet(assets.find(a=>a.asset===rig.id))??{markers:[],layers:[blankLayer('Base')]}}:undefined;
    download(stem+(single?'_'+p.material:'')+'.'+format,await exportMesh(out,format,images,animation,key&&single?{...key,shapes:[key.shapes[shape]]}:key));
  }
  const surfaceMaps=['meshOcclusion','meshCurvature','objectNormals'];
  function mapImage(paint:Painting){
    return surfaceMaps.includes(bakeMap)?bakeSurface(file,p.material,slot,paint.channelImage(destination),bakeMap)
      :adjust(paint.channelImage(readChannel),0,0,0,bakeMap);
  }
  function channels(k:string,value:number,set:(value:number)=>void){
    return <CatalogOptionInput site="mesh-color-channel" label={tr(k)} showLabel
      value={value}
      options={['RGB', 'R', 'G', 'B', 'A'].map((label, i) => ({ value: i - 1, label }))}
      onChange={choiceValue => set(+choiceValue)} />;
  }
  function option(k:string,active:boolean,change:(v:boolean)=>void){
    return <button type="button" aria-pressed={active} onClick={()=>change(!active)}>{tr(k)}</button>;
  }
  function number(k:string,n:number,change:(n:number)=>void,min=-10000,max=10000,step=.01){
    return <label>{tr(k)}<NumberDraftInput value={n} min={min} max={max} step={step} onChange={change}/></label>;
  }
  function slider(k:string,n:number,change:(n:number)=>void,min=0,max=100){
    return <label>{tr(k)}<input type="range" min={min} max={max} value={n} onChange={e=>change(+e.target.value)}/><output>{n}</output></label>;
  }
  function options(list:string[],v:string,change:(v:string)=>void){
    return <div className="mesh-row">{list.map(k=><button type="button" key={k} aria-pressed={k===v} onClick={()=>change(k)}>{tr(k)}</button>)}</div>;
  }
  function input(name:string,accept:string,load:(f:File)=>Promise<void>){
    return <label className="mesh-input"><Upload size={14}/>{tr(name)}<input type="file" accept={accept} onChange={e=>{
      const f=e.target.files?.[0];e.target.value='';if(f)void run(()=>load(f), 'KM-MODEL-MESH-IMPORT-FAILED');
    }}/></label>;
  }
  const brushes=<>
    {slider('radius',size,setSize,1,60)}
    {slider('strength',strength,setStrength,-100)}
    <div className="mesh-row">{option('mirror',mirror,setMirror)}{!rigging&&option('protect',protect,setProtect)}</div>
  </>;
  const boneList=file.bones.map((b, value) => ({ value, label: b.name }));
  const controls=painting?paints?group.current.undo.length:paint?.history.length:back.current.length;
  const redo=painting?paints?group.current.redo.length:paint?.future.length:forward.current.length;
  function reset(texture:boolean){
    if(texture){setPaint(undefined);setChanged(false);setProjection(undefined);}
    else {
      setPackageDraft(undefined);setDraft(undefined);setStack([]);setGenerate(false);setSync(false);
      if(!changed)choose(0,0);
      setBone(0);setKey(undefined);back.current=[];forward.current=[];
    }
    setStatus('');setFailure(null);setOriginal(false);
  }
  function transformTool(v:string){
    setTool(v);setAmount(v==='rotate'?15:v==='scale'?1.1:.05);setGizmo(true);
  }
  useEffect(()=>{
    if(mode!=='modeling'||locked||original||preview)return;
    const onKey=(e:KeyboardEvent)=>{
      if(e.defaultPrevented||e.ctrlKey||e.altKey||e.metaKey||e.isComposing||e.repeat||
        (e.target as HTMLElement)?.closest?.('input,textarea,select,[contenteditable=true],.modal-backdrop'))return;
      const action=({g:'move',r:'rotate',s:'scale'} as Record<string,string>)[e.key.toLowerCase()];
      if(action){e.preventDefault();transformTool(action);}
    };
    window.addEventListener('keydown',onKey);
    return ()=>window.removeEventListener('keydown',onKey);
  },[mode,locked,original,preview]);
  function quick(icon:LucideIcon,k:string,apply:()=>void,active?:boolean,unavailable=false,shortcut=''){
    const label=k==='eyedropper'?t('desk.eyedropper'):tr(k);
    return <ModelToolButton key={k} label={label} title={label+(shortcut?' ('+shortcut+')':'')} icon={icon}
      aria-keyshortcuts={shortcut||undefined} aria-pressed={active} disabled={locked||original||!!preview||unavailable} onClick={apply}/>;
  }
  const rail=mode==='modeling'||isUv?<>{buttons.map((k,i)=>quick([CircleDot,Minus,Square,Shapes][i],k,()=>setSelection(k),selection===k))}
    {mode==='modeling'&&<>
      {['move','rotate','scale'].map((k,i)=>quick([Move,RotateCw,Scaling][i],k,()=>transformTool(k),gizmo&&tool===k,false,'GRS'[i]))}
      {quick(ArrowUpFromLine,'extrude',()=>edit((a,b)=>topology(a,b,selected,'extrude',amount),true),undefined,selected.length<2)}
      {quick(Scissors,'knife',()=>edit((a,b)=>cut(a,b,selected,axis,amount,false),true))}
      {quick(Diamond,'bevel',()=>edit((a,b)=>inset(a,b,selected,amount,true),true),undefined,selected.length<3)}
    </>}</>:mode==='sculpt'?['inflate','smooth','grab'].map((k,i)=>quick([Mountain,Waves,Hand][i],k,()=>setSculptKind(k),sculptKind===k))
    :painting?<>{(paints?['brush','eraser']:['brush','eraser','fill','pencil','clone','gradient']).map((k,i)=>
      quick([Paintbrush,Eraser,PaintBucket,Pencil,Stamp,Blend][i],k,()=>{setSample(false);setBrush({...brush,brush:k});},!sample&&brush.brush===k,!paint))}
      {quick(Pipette,'eyedropper',()=>setSample(!sample),sample,!paint)}
    </>:rigging||expression?<>{quick(Bone,'rest',()=>setAngle(0),undefined,!angle)}
      {rigging&&['normalize','auto','mirror'].map((k,i)=>quick([Equal,Wand2,FlipHorizontal][i],k==='mirror'?'mirrorWeights':k,
        ()=>edit((a,_,f)=>bind(f,a,selectionIds,k,joint)),undefined,joint<0||!s.slots.includes(8)))}</>:null;
  return <div className="mesh-studio" hidden={mode==='paused'} data-inspector={desk.inspector}>
    {tree&&mode!=='paused'&&createPortal(<>
      <div className="desk-filter"><input type="search" value={search} onChange={e=>setSearch(e.target.value)} placeholder={t('desk.search')} aria-label={t('desk.search')}/></div>
      <TreeGroup title={t('modelWorkspace.parts')} search={search} open rows={partList.map(({id,name})=>({
        key:id,name,dirty:changedShapes.has(Number(id.split('/')[0])),selected:id===shape+'/'+part,disabled:locked||changed||!!stack.length||original,
        select:()=>{const [i,j]=id.split('/').map(Number);choose(i,j);}
      }))}/>
      <TreeGroup title={tr('rigging')} search={search} open={rigging||expression} rows={file.bones.map((b,i)=>({
        key:String(i),name:b.name,dirty:changedBones.has(i),selected:bone===i,disabled:locked||original,
        select:()=>{setBone(i);setAngle(0);}
      }))}/>
    </>,tree)}
    {(draft||!!stack.length)&&<DraftReview label={tr('modeling')+' / '+tr('rigging')}>
      <div className="desk-change"><strong>{leaf(base.id)}</strong>
        {plan && <small>{leaf(plan.change.asset)}</small>}
        {packageDraft?.assets.map(a=><small key={a.asset}>{leaf(a.asset)}</small>)}
        {packageDraft?.textures.map(a=><small key={a.texture}>{leaf(a.texture)}</small>)}
        {!!changedBones.size && <small>{tr('rigging')} · {[...changedBones].map(i=>file.bones[i].name).join(', ')}</small>}
        {mode!=='paused'&&!painting&&option('original',original,setOriginal)}
        <button type="button" disabled={locked||changed} onClick={()=>reset(false)}>{t('desk.revert')}</button>
      </div>
      {[...changedShapes].map(index=><div className="desk-change" key={index}>
        <strong>{label(file.shapes[index])}</strong>
        <small>{file.shapes[index].parts.map(item=>item.material).join(', ')}</small>
        {independent && changedShapes.size > 1 &&
          <button type="button" disabled={locked||changed||original} onClick={()=>revertShape(index)}>{t('desk.revert')}</button>}
      </div>)}
    </DraftReview>}
    {changed&&<DraftReview label={tr('paint')}><div className="desk-change">
      {paints ? [...new Set([...group.current.dirty,...group.current.undo.flat()].map(item=>item.texture.id))]
        .map(id=><strong key={id}>{leaf(id)}</strong>) : <strong>{tex?leaf(tex.id):leaf(base.id)}</strong>}
      <button type="button" disabled={locked} onClick={()=>reset(true)}>{t('desk.revert')}</button>
    </div></DraftReview>}
    {rail&&<div className="desk-rail">{rail}</div>}
    <div className="mesh-toolbar">
      {progress&&<button type="button" onClick={()=>{scan.current++;}}>{tr('stopScan')} · {progress}</button>}
      {mode!=='modeling'&&mode!=='paused'&&!!stack.length&&<button type="button" onClick={()=>setStack([])}>{tr('removeModifier')} · {stack.length}</button>}
      <button type="button" title={tr('undo')} disabled={!controls||locked} onClick={()=>history(false)}><Undo2 size={16}/></button>
      <button type="button" title={tr('redo')} disabled={!redo||locked} onClick={()=>history(true)}><Redo2 size={16}/></button>
      <i/>{option('wire',wire,setWire)}{option('isolate',isolate,setIsolate)}
      {!painting&&option('original',original,setOriginal)}
      <span className="mesh-space"/>
      {!painting&&data.files.length>1&&<label><input type="checkbox" checked={sync} disabled={generate} onChange={e=>setSync(e.target.checked)}/>{t('tools.sync')}</label>}
      {data.files.length>1&&<CatalogOptionInput site="mesh-file" label={tr('file')}
        value={lod} disabled={!!draft||changed||locked}
        options={data.files.map((f, value) => ({ value, label: leaf(f.id) }))}
        onChange={choiceValue => setLod(+choiceValue)} />}
      <button type="button" disabled={locked||!(painting?paint:draft||stack.length)} onClick={()=>reset(painting)}>{tr('reset')}</button>
      <button type="button" className="primary-button" disabled={locked||(!painting&&!!stack.length)||(painting?(!changed||blocked):(!draft||!edits||edits.length>12000000))}
        onClick={()=>void run(save, 'KM-MODEL-MESH-STAGE-FAILED')}><Check size={15}/>{tr(painting?'stagePaint':'stage')}</button>
    </div>
    {mode!=='paused'&&<MeshViewport autoFrame={desk.settings.frame} file={visible} shape={visible.shapes[shape]?shape:0} part={visible.shapes[shape]?.parts[part]?part:0}
      mode={mode} joint={joint} selected={original||painting||rigging||mode==='sculpt'?[]:selected} maps={maps} wire={wire} isolate={isolate}
      region={!locked&&!original&&!preview&&(mode==='modeling'||isUv||expression)&&['box','circle','lasso'].includes(selection)?selection:undefined}
      selectRegion={(ids,add)=>setSelected(add?[...new Set([...selected,...ids])]:ids)}
      gizmo={mode==='modeling'&&gizmo&&!locked&&!preview&&tool!=='mirror'?tool:undefined} local={local} snap={snap}
      transform={matrix=>edit(a=>{for(const i of selected)xyz(a.vertices[i]).applyMatrix4(matrix).toArray(a.vertices[i]);recalculate(a);})}
      uv={isUv||painting&&flat} slot={slot} pose={pose} onPick={pick} onFinish={finish} revision={revision}/>}
    {desk.inspector&&mode!=='paused'&&<ModelInspectorDivider inspector={panel} target="mesh-inspector" onResize={right=>desk.update({right})}/>}
    <fieldset id="mesh-inspector" className="mesh-panel" ref={panel} hidden={!desk.inspector} disabled={locked||original}>
      <h3><Box size={16}/>{tr(mode)}<ChevronDown size={14}/></h3>
      <CatalogOptionInput site="mesh-part" label={tr('part')} className="mesh-part"
        value={shape+'/'+part} disabled={changed||!!stack.length}
        options={partList.map(a => ({ value: a.id, label: a.name }))}
        onChange={choiceValue => {
        const [i,j]=choiceValue.split('/').map(Number);choose(i,j);
      }} />
      <div className="mesh-numbers"><span>{selectionIds.length} {tr('vertices')}</span><span>{p.indices.length/3} {tr('faces')}</span></div>
      {packageDraft&&<p role="status">{tr('bundle')} · {packageDraft.assets.length} + {packageDraft.textures.length} {t('modelWorkspace.textures')}</p>}
      {!painting&&edits===null&&<p className="mesh-warning">{tr('projectOnly')}</p>}
      {edits&&edits.length>12000000&&<p className="mesh-warning">{tr('sizeError')}</p>}
      {(busy||status||!initial)&&<p role="status">{tr(!initial?'error':busy?'loading':status)}</p>}

      {(mode==='modeling'||isUv||expression)&&<>
        <h4>{tr('selection')} · {selected.length}</h4>
        {options(buttons,selection,setSelection)}
        {options(['box','circle','lasso'],selection,setSelection)}
        <div className="mesh-row">{['grow','shrink','edgeLoop'].map(k=>
          <button type="button" key={k} disabled={!selected.length||k==='edgeLoop'&&selected.length!==2}
            onClick={()=>setSelected(extend(s,p,selected,k))}>{tr(k)}</button>)}</div>
        <div className="mesh-row">
          <button type="button" onClick={()=>setSelected(selectionIds)}>{tr('all')}</button>
          <button type="button" onClick={()=>setSelected([])}>{tr('none')}</button>
        </div>
        {isUv&&<>
          <h4>{tr('channel')}</h4>
          <div className="mesh-row">{[6,16].map((n,i)=><button key={n} type="button" disabled={!s.slots.includes(n)} aria-pressed={slot===n}
            onClick={()=>setChannel(n)}>UV {i+1}</button>)}</div>
        </>}
        <h4>{tr('transform')}</h4>
        {options(['move','rotate','scale','mirror'],tool,v=>{setTool(v);setAmount(v==='rotate'?15:v==='scale'?1.1:.05);})}
        <div className="mesh-row">
          {[...(isUv?'UV':'XYZ')].map((k,i)=><button type="button" key={k} aria-pressed={axis===i} onClick={()=>setAxis(i)}>{k}</button>)}
        </div>
        {mode==='modeling'&&tool!=='mirror'&&<>
          <div className="mesh-row">{option('gizmo',gizmo,setGizmo)}{gizmo&&option('local',local,setLocal)}</div>
          {gizmo&&number('snap',snap,setSnap,0)}
        </>}
        {number('value',amount,setAmount)}
        {slider('falloff',radius,setRadius)}
        <button type="button" className="mesh-apply" disabled={!selected.length||isUv&&!s.slots.includes(slot)}
          onClick={()=>edit(a=>transform(a,selected,isUv?slot:0,tool,isUv?axis%2:axis,amount,radius*(isUv?1:measure)/100))}>{tr('apply')}</button>
        {mode==='modeling'&&<>
          <Presets kind="accessories" label={tr('accessories')} disabled={locked||!!stack.length}
            read={()=>accessory(s,p,selected)} apply={item=>edit((a,b,f)=>{
              const ids=attach(f,a,b,item);
              choose(shape,a.parts.length-1,ids);
            })}/>
          <details><summary>{tr('modifiers')} · {stack.length}</summary>
            <div className="mesh-row">{['mirror','smooth','subdivide','remesh','shrinkwrap'].map(kind=>
              <button type="button" key={kind} disabled={stack.length>=8} onClick={()=>setStack([...stack,{kind,axis,value:kind==='mirror'?0:50}])}>{tr(kind)}</button>)}</div>
            {stack.map((item,i)=><div key={i}>
              <div className="mesh-row"><span>{i+1} · {tr(item.kind)} {item.kind==='mirror'?'XYZ'[item.axis]:''}</span>
              <button type="button" onClick={()=>setStack(stack.filter((_,n)=>n!==i))}>{tr('removeModifier')}</button></div>
              {item.kind!=='subdivide'&&number(item.kind==='remesh'?'cells':'value',item.value,value=>setStack(stack.map((a,n)=>n===i?{...a,value}:a)),item.kind==='mirror'?-10000:item.kind==='remesh'?2:1,item.kind==='mirror'?10000:item.kind==='remesh'?512:100)}
            </div>)}
            {preview===null&&<PublishedInlineEditorError domain="workflow.modelViewer" message={tr('error')} />}
            {!!stack.length&&<div className="mesh-row"><button type="button" disabled={!preview} onClick={()=>{if(preview){commit(preview);setStack([]);setSelected([]);}}}>{tr('apply')}</button>
              <button type="button" onClick={()=>setStack([])}>{tr('reset')}</button></div>}
          </details>
          <details><summary>{tr('surface')}</summary>
            <div className="mesh-row">
              {['inset','bevel'].map(k=><button type="button" key={k} disabled={selected.length<3}
                onClick={()=>edit((a,b)=>inset(a,b,selected,amount,k==='bevel'),true)}>{tr(k)}</button>)}
              {['knife','loopCut'].map(k=><button type="button" key={k} disabled={k==='loopCut'&&selected.length<2}
                onClick={()=>edit((a,b)=>cut(a,b,selected,axis,amount,k==='loopCut'),true)}>{tr(k)} · {'XYZ'[axis]}</button>)}
            </div>
            <div className="mesh-row">{number('cells',resolution,setResolution,2,512)}
              <button type="button" onClick={()=>edit((a,b)=>remesh(a,b,resolution),true)}>{tr('remesh')}</button>
            </div>
          </details>
          <h4>{tr('topology')}</h4>
          <CatalogOptionInput site="mesh-material" label={t('modelEditor.material')} showLabel
            value={p.material} disabled={!!stack.length}
            options={[...new Set([...(base.availableMaterials ?? []), ...base.shapes.flatMap(a => a.parts.map(b => b.material))])]
              .map(name => ({ value: name, label: name }))}
            onChange={choiceValue => {
              const name=choiceValue;
              edit((_,part)=>{part.material=name;setTextureId('');});
            }} />
          {s.parts.length>1&&<button type="button" disabled={!!stack.length}
            onClick={()=>edit(a=>{a.parts.splice(part,1);compact(a);choose(shape,0);},true)}>{tr('removePart')}</button>}
          <div className="mesh-row">{['extrude','merge','subdivide','separate','reduce','delete'].map(k=>
            <button type="button" key={k} disabled={selected.length<2} onClick={()=>edit((a,b)=>topology(a,b,selected,k,amount),true)}>{tr(k)}</button>)}</div>
        </>}
        {isUv&&<>
          <div className="mesh-row">
            <button type="button" onClick={()=>edit((a,b)=>unwrap(a,b,slot,false))}>{tr('unwrap')}</button>
            <button type="button" onClick={()=>edit((a,b)=>unwrap(a,b,slot,true))}>{tr('pack')}</button>
            <button type="button" disabled={selected.length<3} onClick={()=>edit((a,b)=>topology(a,b,selected,'seam',0),true)}>{tr('seam')}</button>
          </div>
          <details><summary>{tr('charts')}</summary>
            <div className="mesh-row">{number('angle',chartAngle,setChartAngle,1,89)}
              <button type="button" onClick={()=>edit((a,b)=>charts(a,b,slot,chartAngle),true)}>{tr('charts')}</button>
              <button type="button" onClick={()=>edit((a,b)=>relax(a,b,slot,selected))}>{tr('relax')}</button>
              <button type="button" disabled={!selected.length} onClick={()=>edit((a,b)=>stitch(a,b,slot,selected))}>{tr('stitch')}</button>
            </div>
          </details>
          <button type="button" onClick={()=>void run(()=>setUvChecks(inspectUv(s,p,slot)))}>{tr('checkUv')}</button>
          {uvChecks&&<div className="mesh-row">{(['overlap','stretched'] as const).map(k=><button type="button" key={k} onClick={()=>setSelected(uvChecks[k])}>
            {tr(k)} · {uvChecks[k].length}</button>)}</div>}
          <button type="button" onClick={()=>void run(async()=>download(stem+'.uv.png',await png(layout(s,p,slot,tex?.width??1024,tex?.height??1024,false))))}>
            <Download size={14}/>{tr('layoutPng')}</button>
        </>}
      </>}
      {mode==='sculpt'&&<><h4>{tr('brush')}</h4>{options(['inflate','smooth','grab'],sculptKind,setSculptKind)}
        {options(['flatten','pinch','crease'],sculptKind,setSculptKind)}
        {options(['clay','scrape'],sculptKind,setSculptKind)}
        {option('adaptive',adaptive,setAdaptive)}
        {adaptive&&<>{slider('density',detail,setDetail,1,12)}<small>{tr('detailHint')}</small></>}
        <small>{s.vertices.length} · {tr('penHint')}</small>
        <Presets kind="sculpt" label={tr('presets')} disabled={locked}
          read={()=>({size,strength,mirror,sculptKind,power})} apply={v=>{
            setSize(v.size);setStrength(v.strength);setMirror(v.mirror);setSculptKind(v.sculptKind);setPower(v.power);
          }}/>
        {brushes}{slider('falloff',power,setPower,1,6)}<small>{selected.length} · {tr('protect')}</small><p>{tr('sculptHint')}</p></>}
      {(rigging||expression)&&activeBone&&<>
        <h4>{tr('bone')}</h4>
        <CatalogOptionInput site="mesh-bone" label={tr('bone')} className="mesh-bone"
          value={bone}
          options={boneList}
          onChange={choiceValue => {setBone(+choiceValue);setAngle(0);}} />
        {expression&&<div className="mesh-row">{file.bones.map((b,i)=>({b,i})).filter(({b})=>/jaw|eye|lid|lip|mouth|brow|tongue/i.test(b.name))
          .slice(0,14).map(({b,i})=><button type="button" key={i} aria-pressed={bone===i} onClick={()=>setBone(i)}>{b.name}</button>)}</div>}
        {slider('pose',angle,setAngle,-90,90)}
        <button type="button" onClick={()=>setAngle(0)}>{tr('rest')}</button>
        {rigging&&<>
          <h4>{tr('weights')}</h4>
          {joint>=0&&s.slots.includes(8)?<>
            {brushes}
            <div className="mesh-row">{['normalize','auto','segments','mirror'].map(k=><button type="button" key={k}
              onClick={()=>edit((a,_,f)=>bind(f,a,selectionIds,k,joint))}>{tr(k==='mirror'?'mirrorWeights':k)}</button>)}</div>
          </>:<p>{tr('rigid')}</p>}
        </>}
        {expression&&<>
          <button type="button" disabled={!angle} onClick={()=>edit((_,__,f)=>{bakePose(f,pose);setAngle(0);})}>{tr('bakePose')}</button>
          <h4>{tr('shape')}</h4>
          <button type="button" onClick={()=>setKey(file)}>{tr('capture')}</button>
          {key&&<>
            {slider('blend',blend,setBlend)}
            <button type="button" onClick={()=>edit((a,_,f)=>{
              if(diff(base,key)===null||diff(base,f)===null)throw Error();
              a.vertices.forEach((v,i)=>xyz(base.shapes[shape].vertices[i]).lerp(xyz(key.shapes[shape].vertices[i]),blend/100).toArray(v));
              recalculate(a);
            })}>{tr('blendApply')}</button>
          </>}
        </>}
        <details><summary>{tr('skeleton')}</summary>
          <small>{tr('extendHint')}</small>
          {plan&&<p>{tr('newJoint')} · {plan.extensions.length}</p>}
          {skeleton&&<>
            <div className="mesh-row">
              {input('restPose',skeleton.endsWith('.trskl')?'.trskl':'.gfbmdl',async f=>{
                const donor=await readNative(paths,model,base,f,undefined,undefined,skeleton);
                edit((_,__,target)=>setRestCount(transferRestPose(target,donor)));
              })}
              <button type="button" onClick={()=>void run(async()=>download(leaf(skeleton),
                await writeNative(paths,model,skeleton,false,bundleChanges(),[])))}>
                <Download size={14}/>{tr('nativeRig')}</button>
            </div>
            {restCount>0&&<small>{tr('matched')} · {restCount} / {file.bones.length}</small>}
          </>}
          {edits === null && <details><summary>{tr('bakeRig')}</summary>
            <small>{tr('bakeRigHelp')}</small>
            <button type="button" onClick={() => edit((_, __, f) => {
              bakeRig(base, f);
              if (diff(base, f) === null) throw Error('joint');
              setBone(0);
            })}>{tr('bakeRig')}</button>
          </details>}
          <input aria-label={tr('name')} value={rename} maxLength={64} onChange={e=>setRename(e.target.value)}/>
          <CatalogOptionInput site="mesh-parent" label={tr('parent')} showLabel
            value={parent}
            options={[{ value: -1, label: '/' }, ...boneList.slice(0, bone)]}
            onChange={choiceValue => setParent(+choiceValue)} />
          {number('value',amount,setAmount)}
          <div className="mesh-row">{['X','Y','Z'].map((k,i)=><button type="button" key={k} aria-pressed={axis===i} onClick={()=>setAxis(i)}>{k}</button>)}</div>
          <div className="mesh-row">
            <button type="button" disabled={!rename.trim()||file.bones.some((b,i)=>i!==bone&&b.name===rename)}
              onClick={()=>edit((_,__,f)=>{Object.assign(f.bones[bone],{name:rename,parent});})}>{tr('apply')}</button>
            <button type="button" onClick={()=>edit((_,__,f)=>{f.bones[bone].translation[axis]+=amount;})}>{tr('offset')}</button>
            <button type="button" disabled={!rename.trim()||file.bones.some(b=>b.name===rename)||file.bones.length>=512||file.joints.length>=512}
              onClick={()=>edit((_,__,f)=>{
                appendBone(f,rename,bone,[0,1,2].map(i=>i===axis?amount:0));
                setBone(f.bones.length-1);
              })}>{tr('add')}</button>
            <button type="button" disabled={bone===0||file.bones.some(b=>b.parent===bone)||file.shapes.some(a=>a.rigid===bone||
              a.vertices.some(v=>v.slice(8,12).some((j,i)=>file.joints[j]===bone&&v[12+i]>0)))}
              onClick={()=>edit((_,__,f)=>{
                f.bones.splice(bone,1);for(const b of f.bones)if(b.parent>bone)b.parent--;
                f.joints=f.joints.map(j=>j===bone?-1:j>bone?j-1:j);
                if(bone>=base.bones.length&&bone===f.bones.length&&f.joints.at(-1)===-1)f.joints.pop();
                for(const a of f.shapes)if(a.rigid>bone)a.rigid--;setBone(0);
              })}>{tr('remove')}</button>
          </div>
        </details>
      </>}
      {painting&&<>
        <CatalogOptionInput site="mesh-texture" label={tr('texture')}
          value={tex?.id??''} disabled={changed}
          options={data.textures.filter(a => a.materials.includes(p.material)).map(a => ({ value: a.id, label: leaf(a.id) }))}
          onChange={choiceValue => {setTextureId(choiceValue);setPaint(undefined);}} />
        {blocked?<p>{tr('pending')}</p>:!paint?<button type="button" className="mesh-open" disabled={!tex?.editable}
          onClick={()=>void run(async()=>{
            const source=await full(tex);
            setPaint(Painting.fromPixels(tex,source.pixels,layout(s,p,6,tex.width,tex.height,true)));
          })}>{tr('open')}</button>:<>
          <div className="mesh-row"><button type="button" aria-pressed={!flat} onClick={()=>setFlat(false)}>3D</button>
            <button type="button" disabled={!!paints} aria-pressed={flat} onClick={()=>setFlat(true)}>2D</button></div>
          <h4>{tr('brush')} · {paint.image.width} × {paint.image.height}</h4>
          {colorMap(tex)&&<details open={!!paints}><summary>{t('tools.project')}</summary>
            {!paints?<button type="button" disabled={changed} onClick={()=>void run(()=>startProjection(paint))}>{t('tools.project')}</button>:<>
              <small>{t('tools.stamp')} · {new Set(paints.values()).size}</small>
              <div className="mesh-row">{input('import','.png',async f=>{
                const bitmap=await createImageBitmap(f);
                try{
                  if(bitmap.width*bitmap.height>16777216)throw Error('size');
                  const out=pixels(bitmap.width,bitmap.height);
                  out.getContext('2d')!.drawImage(bitmap,0,0);setStamp(out);
                }finally{bitmap.close();}
              })}
              {stamp&&<button type="button" onClick={()=>setStamp(undefined)}>PNG ×</button>}
              {!changed&&<button type="button" onClick={()=>setProjection(undefined)}>{tr('brush')}</button>}</div>
            </>}
          </details>}
          {!paints&&<Presets kind="brushes" label={tr('presets')} disabled={locked} read={()=>brush} apply={v=>setBrush(v)}/>}
          {paints?options(['brush','eraser'],brush.brush,v=>setBrush({...brush,brush:v})):options(['brush','pencil','eraser','fill','gradient','clone'],brush.brush,v=>setBrush({...brush,brush:v}))}
          <div className="mesh-row">{(['color','second'] as const).map(k=><input key={k} type="color" aria-label={tr(k)} value={brush[k]} onChange={e=>setBrush({...brush,[k]:e.target.value})}/>)}</div>
          {slider('width',brush.width,v=>setBrush({...brush,width:v}),1,256)}
          {slider('opacity',brush.opacity,v=>setBrush({...brush,opacity:v}),1)}
          <div className="mesh-row">{!paints&&option('mask',brush.mask,v=>setBrush({...brush,mask:v}))}{option('mirror',brush.mirror,v=>setBrush({...brush,mirror:v}))}</div>
          <p>{tr('sample')}</p>
          {!paints&&<>
          {colorMap(tex)&&<details><summary>{t('tools.adjust')}</summary>
            {['H','S','L'].map((v,i)=><label key={v}>{v}<input type="range" min={i?-100:-180} max={i?100:180}
              value={hsl[i]} onChange={e=>setHsl(hsl.map((n,j)=>j===i?+e.target.value:n))}/><output>{hsl[i]}</output></label>)}
            <fieldset disabled={paint.layers.length>=8||paint.layers.length*paint.image.width*paint.image.height>24000000}>
              <button type="button" onClick={()=>void run(()=>applyColor(paint))}>+ HSL</button>
              {regular&&<button type="button" onClick={()=>void run(()=>applyColor(paint,regular))}>{t('tools.regular')}</button>}
            </fieldset>
            {variants && variants.length > 1 && !changed && <VariantColors key={p.material + tex.id}
              paths={paths} variants={variants} material={p.material} hsl={hsl} run={action => run(action, 'KM-MODEL-TEXTURE-STAGE-FAILED')}
              stage={async batch=>{
                if(!await onStage(model,batch))throw Error();
                if(batch.some(c=>c.texture===tex.id))setPaint(undefined);
              }}/>}
            <div className="mesh-row">{['normal','roughness'].map(k=><button type="button" key={k}
              onClick={()=>void run(async()=>download(leaf(tex.id)+'_'+k+'.png',await png(adjust(paint.image,0,0,0,k))))}>
              <Download size={14}/>{t('tools.'+k)} PNG</button>)}</div>
          </details>}
          <details><summary>{tr('maps')}</summary>
            {!surfaceMaps.includes(bakeMap)&&channels('sourceChannel',readChannel,setReadChannel)}
            <CatalogOptionInput site="mesh-bake-map" label={tr('maps')}
              value={bakeMap}
              options={['normal', 'roughness', 'metallic', 'emission', 'opacity', 'threshold', 'curvature', 'occlusion', ...surfaceMaps, 'checker', 'stripes', 'grain']
                .map(value => ({ value, label: ['normal', 'roughness'].includes(value) ? t('tools.' + value) : tr(value) }))}
              onChange={setBakeMap} />
            {channels('destination',destination,setDestination)}
            <small>{tr(surfaceMaps.includes(bakeMap)?'surfaceHint':'mapHint')}</small>
            <div className="mesh-row"><button type="button" onClick={()=>void run(()=>{
              paint.channel(mapImage(paint),destination);
              setRevision(r=>r+1);setChanged(true);
            })}>{tr('apply')}</button>
            <button type="button" onClick={()=>void run(async()=>download(leaf(tex.id)+'_'+bakeMap+'.png',
              await png(mapImage(paint))))}><Download size={14}/> PNG</button>
            {input('import','.png,.dds',async f=>{
              const image=await readLayer(f,paint.image.width,paint.image.height);
              paint.channel(image,destination);setRevision(r=>r+1);setChanged(true);
            })}</div>
          </details>
          <h4>{tr('layers')}</h4>
          <div className="mesh-row">{paint.layers.map((_,i)=><button type="button" key={i} aria-pressed={i===paint.index}
            onClick={()=>{paint.index=i;setRevision(v=>v+1);}}>{i+1}</button>)}
            <button type="button" disabled={paint.layers.length>=8||paint.layers.length*paint.image.width*paint.image.height>24000000}
              onClick={()=>{paint.index=paint.layers.push(pixels(paint.image.width,paint.image.height))-1;setRevision(v=>v+1);}}>+</button></div>
          <MeshLayers key={tex.id} paint={paint} refresh={()=>{setChanged(true);setRevision(v=>v+1);}}/>
          <div className="mesh-row">{input('import','.png,.dds',async f=>{
            const layer=await readLayer(f,paint.image.width,paint.image.height);
            paint.record();paint.layers[paint.index]=layer;paint.render();setChanged(true);setRevision(v=>v+1);
          })}
            <button type="button" onClick={()=>download(leaf(tex.id)+'.dds',dds(paint.image,paint.rgba()))}>DDS</button>
            <button type="button" onClick={()=>void run(async()=>download(leaf(tex.id)+'.png',await paint.toPng()))}>PNG</button>
          </div></>}
        </>}
      </>}
      {mode==='exchange'&&<>
        <h4>{tr('native')}</h4>
        <div className="mesh-row">
          {input('importNative','.zip,'+base.id.slice(base.id.lastIndexOf('.')),async f=>{
            setPackageDraft(undefined);
            const next=await readNative(paths,model,base,f,(assets,textures)=>setPackageDraft({assets,textures}));
            commit(next);choose(0,0);setBone(0);
          })}
          <button type="button" disabled={edits===null} onClick={()=>void run(()=>native(false), 'KM-MODEL-MESH-EXPORT-FAILED')}><Download size={14}/>{tr('file')}</button>
          <button type="button" disabled={edits===null} onClick={()=>void run(()=>native(true), 'KM-MODEL-MESH-EXPORT-FAILED')}><Download size={14}/>{tr('bundle')}</button>
        </div>
        <h4>{tr('import')}</h4>
        {input('file','.glb,.gltf,.fbx,.dae,.obj,.kmesh',async f=>{
          if(f.size>96000000)throw Error('size');
          const loaded=/[.]kmesh$/i.test(f.name)?sourceParts(meshSchema.parse(JSON.parse(await f.text()).file)):await importMesh(f);
          setAssigned({});setSources(loaded);setSource(Math.max(0,matchParts(file,loaded)[partList.findIndex(a=>a.id===shape+'/'+part)]));
        })}
        {sources.length>0&&<>
          <CatalogOptionInput site="mesh-source" label={tr('source')}
            value={source}
            options={sources.map((o, value) => ({ value, label: o.name || String(value + 1) }))}
            onChange={choiceValue => setSource(+choiceValue)} />
          <div className="mesh-row">{option('fit',fit,setFit)}{option('weights',weights,setWeights)}</div>
          {number('rotate',turn,setTurn,-360,360,90)}
          <button type="button" onClick={()=>edit((a,b,f)=>replacePart(f,a,b,sources[source],fit,turn,weights),true)}>{tr('replace')}</button>
          <details className="mesh-conform"><summary>{tr('conform')}</summary>
            <p>{tr('conformHelp')}</p>
            {slider('blend',influence,setInfluence,1)}
            <button type="button" onClick={()=>edit((a,b,f)=>{
              conform(a,b,sources[source],fit,turn,influence);
              meshSchema.parse(f);
            },true)}>{tr('conform')}</button>
          </details>
          <details className="mesh-matches" open={mappingOpen} onToggle={e=>setMappingOpen(e.currentTarget.open)}>
            <summary>{tr('match')} · {matches.filter(i=>i>=0).length} / {matches.length}</summary>
            {mappingOpen&&<>
              <p>{tr('matchHelp')}</p>
              <div className="mesh-row">
                <button type="button" onClick={()=>setAssigned({})}>{tr('match')}</button>
                <button type="button" onClick={()=>setAssigned(matches.map(()=>-1))}>{tr('none')}</button>
              </div>
              <div className="mesh-pairs">{partList.map((a,i)=><div key={a.id} title={a.name}>
                <span>{a.name}</span>
                {partList.length*sources.length<16000||a.id===shape+'/'+part?
                  <CatalogOptionInput site="mesh-match" label={a.name}
                    value={matches[i]}
                    options={[{ value: -1, label: tr('skip') }, ...sources.map((o, value) => ({ value, label: o.name || String(value + 1) }))]}
                    onChange={choiceValue => setAssigned({...assigned,[i]:+choiceValue})} />:
                  <button type="button" onClick={()=>{const [si,pi]=a.id.split('/').map(Number);choose(si,pi);}}>
                    {sources[matches[i]]?.name??tr('skip')}
                  </button>}
              </div>)}</div>
              {slider('blend',influence,setInfluence,1)}
              <button type="button" disabled={!matches.some(i=>i>=0)} onClick={()=>edit((_,__,f)=>{
                let n=0;
                for(const a of f.shapes)fitParts(a,a.parts.map(()=>sources[matches[n++]]),fit,turn,influence);
                meshSchema.parse(f);
              },true)}>{tr('fitMatched')}</button>
            </>}
            <button type="button" disabled={!matches.some(i=>i>=0)} onClick={()=>edit((_,__,f)=>{
              let n=0;
              for(const a of f.shapes)for(const b of a.parts){
                const i=matches[n++];if(i>=0)replacePart(f,a,b,sources[i],fit,turn,weights);
              }
            },true)}>{tr('matched')}</button>
          </details>
          {weights&&skeleton&&option('extendSkin',extendSkin,setExtendSkin)}
          <button type="button" disabled={!sources.length||!!stack.length} onClick={()=>edit((_,__,f)=>{
            const report=replaceCharacter(f,sources,fit,turn,weights,extendSkin&&!!skeleton);
            if(report.added&&!rigPlan(base,f,properties,assets))throw Error('joint');
            setTransfer(report);
            setSync(false);setGenerate(lod===0&&data.files.length>1);choose(0,0);
          },true)}>{tr('character')}</button>
          {transfer&&<small>{tr('weights')} · {transfer.matched} / {tr('transferred')} · {transfer.transferred}{transfer.added>0&&' · '+tr('newJoint')+' '+transfer.added}</small>}
          <button type="button" disabled={sources.length!==partList.length} onClick={()=>edit((_,__,f)=>{
            let n=0;
            for(const a of f.shapes)for(const b of a.parts)replacePart(f,a,b,sources[n++],fit,turn,weights);
          },true)}>{tr('replaceAll')}</button>
        </>}
        <h4>{tr('export')}</h4>
        <CatalogOptionInput site="mesh-format" label={tr('format')}
          value={format}
          options={['glb', 'gltf', 'fbx', 'obj', 'dae'].map(value => ({ value, label: value.toUpperCase() }))}
          onChange={setFormat} />
        {option('single',single,setSingle)}
        {clip&&['glb','gltf','fbx'].includes(format)&&<p>{leaf(clip)}</p>}
        <button type="button" disabled={format==='fbx'&&!clip} onClick={()=>void run(output, 'KM-MODEL-MESH-EXPORT-FAILED')}><Download size={14}/>{tr('export')}</button>
      </>}
      {mode==='validation'&&<>
        {lod===0&&data.files.length>1&&<label><input type="checkbox" checked={generate} onChange={e=>{
          setGenerate(e.target.checked);setSync(false);
          if(e.target.checked&&!draft)commit(structuredClone(file));
        }}/>{tr('generate')}</label>}
        <button type="button" disabled={locked} onClick={()=>void run(validate, 'KM-MODEL-MESH-VALIDATION-FAILED')}>{t('tools.verify')}</button>
        <div className="mesh-row">
          {!!clips?.length&&<button type="button" onClick={()=>void run(()=>review(true))}>{tr('allClips')}</button>}
          {(variants?.length??0)>1&&<button type="button" onClick={()=>void run(()=>review(false))}>{tr('variants')}</button>}
        </div>
        {checks.map(({title,go},i)=>go?<button key={i} type="button" disabled={locked} onClick={go}>{title}</button>:<small key={i}>{title}</small>)}
        <h4><Scan size={14}/>{tr('validation')} · {report.length}</h4>
        {!report.length&&<p>{tr('clear')}</p>}
        {report.map(({shape:i,kind,ids})=><button type="button" key={i+kind} onClick={()=>{
          const set=new Set(ids);choose(i,Math.max(0,file.shapes[i].parts.findIndex(b=>b.indices.some(n=>set.has(n)))),ids);
        }}>{label(file.shapes[i])} / {tr(kind)} · {ids.length}</button>)}
        <button type="button" onClick={()=>edit(a=>recalculate(a))}>{tr('recalculate')}</button>
        <button type="button" disabled={!s.slots.includes(8)||!file.joints.some(n=>n>=0)} onClick={()=>edit((a,_,f)=>bind(f,a,selectionIds,'normalize',file.joints.findIndex(n=>n>=0)))}>{tr('normalize')}</button>
      </>}
      {!painting&&<details open={mode==='exchange'}><summary>{tr('project')}</summary>
        <div className="mesh-row">
          <button type="button" onClick={()=>download(stem+'.kmesh',new Blob([JSON.stringify({file,key})]))}>{tr('save')}</button>
          {input('load','.kmesh',async f=>{
            if(f.size>96000000)throw Error('size');
            const raw=JSON.parse(await f.text()),next=meshSchema.parse(raw.file);
            if(next.binding!==base.binding||next.id!==base.id||next.sourceHash!==base.sourceHash)throw Error();
            setKey(raw.key?meshSchema.parse(raw.key):undefined);setAssigned({});commit(next);choose(0,0);setBone(0);
          })}
        </div>
      </details>}
    </fieldset>
    <div className="mesh-footer"><span>{mode==='modeling'?('G '+tr('move')+' · R '+tr('rotate')+' · S '+tr('scale')):painting?tr('sample'):tr('navigation')}</span><span>{leaf(base.id)}</span></div>
  </div>;
}
