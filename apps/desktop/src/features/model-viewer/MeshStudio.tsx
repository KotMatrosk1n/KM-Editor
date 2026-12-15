/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useMemo, useRef, useState } from 'react';
import type { Mesh } from 'three';
import { ChevronDown, Undo2, Redo2, Scan, Box, Check, Download, Upload } from 'lucide-react';
import type { ProjectPaths } from '../../bridge/contracts';
import { useLocalization } from '../../localization';
import { conform, fitParts } from './meshProjection';
import { materialImage, previewImage, surface } from './meshMaterials';
import { type ModelProperties, loadTextureSample, loadTextureImage, loadModelTextures, type AssetChange, type ModelTexture, type TextureChange } from './modelTextureBridge';
import { analyzeGround } from './groundAnalysis';
import { adjust, collectPaintChanges, projectStroke } from './surfacePaint';
import { blankLayer } from './motion';
import { download, loadRig, readSheet } from './motionBridge';
import { MeshLayers } from './MeshLayers';
import { MeshViewport, type Pick } from './MeshViewport';
import { transferLevels } from './meshLevels';
import { diff, islands, label, loadMesh, readNative, writeNative, meshSchema, issues, resume, span, topology, transform, unwrap, recalculate, xyz,
  type MeshFile, type Shape, type Part } from './mesh';
import { bakePose, matchParts, sourceParts, exportMesh, importMesh, pixels, replacePart, textureFor } from './meshExchange';
import { dds, layout, Painting, png, readLayer, type PaintSettings } from './meshPaint';
import { bind, sculpt, inspectUv } from './meshBrush';

type Props = {
  inspect?:(tab:'animation'|'materials'|'textures',frame?:number)=>void;
  regular?:string; paths:ProjectPaths; properties:ModelProperties|null; model:string; mode:string; clip?:string; textures:TextureChange[]; assets:AssetChange[];
  disabled:boolean; blocked:boolean; onDirty:(d:boolean)=>void; onPaint:(d:boolean)=>void;
  onAsset:(id:string,c:AssetChange|AssetChange[])=>Promise<boolean>; onStage:(id:string,c:TextureChange|TextureChange[])=>Promise<boolean>;
};
const leaf = (id:string) => id.split('/').at(-1)!;
const buttons = ['vertex','edge','face','island'];
export default function MeshStudio(props: Props) {
  const {t} = useLocalization();
  const [data,setData] = useState<{files:MeshFile[];textures:ModelTexture[]}>();
  const [error,setError] = useState(false);
  const [lod,setLod] = useState(0);
  useEffect(()=>{
    let live=true;
    Promise.all([loadMesh(props.paths,props.model),loadModelTextures(props.paths,props.model)])
      .then(([mesh,textures])=>{ if(live) setData({...mesh,textures}); }).catch(()=>{if(live)setError(true);});
    return ()=>{live=false;};
  },[props.model,props.paths]);
  if (!data) return <p role="status">{t(error?'mesh.error':'mesh.loading')}</p>;
  return <Editor key={lod} {...props} data={data} lod={lod} setLod={setLod}/>;
}
type EditorProps = Props & {data:{files:MeshFile[];textures:ModelTexture[]};lod:number;setLod:(n:number)=>void};
function Editor({data,regular,inspect,lod,setLod,mode,paths,model,properties,assets,clip,textures,disabled,blocked,onDirty,onPaint,onStage,onAsset}:EditorProps) {
  const {t}=useLocalization();
  const tr=(k:string)=>t('mesh.'+k);
  const base=data.files[lod];
  const saved=assets.find(a=>a.asset===base.id)?.geometry;
  const initial=useMemo(()=>{try{return resume(base,saved);}catch{return null;}},[base,saved]);
  const [sync,setSync]=useState(false);
  const [draft,setDraft]=useState<MeshFile>();
  const file=draft??initial??base;
  const back=useRef<MeshFile[]>([]),forward=useRef<MeshFile[]>([]),stroke=useRef<MeshFile|null>(null);
  const [shape,setShape]=useState(0), [part,setPart]=useState(0), [selected,setSelected]=useState<number[]>([]);
  const s=file.shapes[shape]??file.shapes[0], p=s.parts[part]??s.parts[0];
  const [status,setStatus]=useState(''),[busy,setBusy]=useState(false);
  const [selection,setSelection]=useState('face'),[axis,setAxis]=useState(0),[amount,setAmount]=useState(.05);
  const [tool,setTool]=useState('move'),[radius,setRadius]=useState(0),[size,setSize]=useState(10);
  const [strength,setStrength]=useState(35),[mirror,setMirror]=useState(false),[smooth,setSmooth]=useState(false);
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
  const [weights,setWeights]=useState(false),[turn,setTurn]=useState(0),[format,setFormat]=useState('glb'),[single,setSingle]=useState(false);
  const [key,setKey]=useState<MeshFile>(),[blend,setBlend]=useState(50);
  const [uvChecks,setUvChecks]=useState<{overlap:number[],stretched:number[]}>();
  const isUv=mode==='uv',painting=mode==='paint',rigging=mode==='rigging',expression=mode==='expressions';
  const slot=isUv && s.slots.includes(channel)?channel:6;
  const tex=data.textures.find(a=>a.id===textureId)??textureFor(data.textures,p.material);
  const [projection,setProjection]=useState<Map<string,Painting>>();
  const [stamp,setStamp]=useState<HTMLCanvasElement>();
  const [hsl,setHsl]=useState([0,0,0]);
  const group=useRef({undo:[] as Painting[][],redo:[] as Painting[][],dirty:new Set<Painting>()});
  const paints=paint&&projection?.get(p.material)===paint?projection:undefined;
  useEffect(()=>{if(!paint){
    setProjection(undefined);setStamp(undefined);
    group.current={undo:[],redo:[],dirty:new Set()};
  }},[paint]);
  const colorMap=(a:ModelTexture)=>/_(alb|col|lyc|albedo|diffuse)(?:[._]|$)/i.test(a.id);
  const joint=file.joints.indexOf(bone);
  const pose=useMemo(()=>new Map<number,number>(angle&&(rigging||expression)?[[bone,angle]]:[]),[angle,bone,rigging,expression]);
  const edits=useMemo(()=>draft ? diff(base,draft) : saved,[base,draft,saved]);
  const [samples,setSamples]=useState<ModelTexture[]>([]);
  useEffect(()=>{
    let live=true;
    const changed=data.textures.filter(image=>textures.some(c=>c.texture===image.id && c.changes.length));
    if (!changed.length) {setSamples([]);return;}
    void Promise.all(changed.map(async image=>{
      const rules=textures.find(c=>c.texture===image.id)!.changes;
      return {...image,...await loadTextureSample(paths,model,image,rules)};
    })).then(values=>{if(live)setSamples(values);}).catch(()=>{if(live)setStatus('error');});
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
        result.set(material,paint?.texture===tex?paint.image:pixels(preview.thumbnailWidth,preview.thumbnailHeight,preview.pixels));
      } else if(recipe.base) {
        result.set(material,previewImage(recipe)!);
      }
    }
    return result;
  },[base,paint,paints,tex,p.material,painting,data.textures,file.shapes.length,samples,properties,assets]);
  const report=useMemo(()=>mode==='validation'?issues(file,base):[],[file,base,mode]);
  const selectionIds=useMemo(()=>Array.from(new Set(p.indices)),[p]);
  const measure=useMemo(()=>span(s.vertices),[s]);
  const activeBone=file.bones[bone];
  const locked=busy||disabled||!initial;
  const partList=file.shapes.flatMap((a,i)=>a.parts.map((b,j)=>({id:i+'/'+j,name:label(a)+' / '+b.material+(a.parts.length>1?' '+(j+1):'')})));
  const showOriginal=original && !!initial;
  const visible=showOriginal?initial!:file;
  useEffect(()=>onDirty(!!draft),[draft,onDirty]);
  useEffect(()=>onPaint(changed),[changed,onPaint]);
  useEffect(()=>{setOriginal(false);setStatus('');setAngle(0);},[mode]);
  useEffect(()=>{setRename(activeBone?.name??'');setParent(activeBone?.parent??-1);},[bone,activeBone?.name,activeBone?.parent]);
  useEffect(()=>{setUvChecks(undefined);},[s,p,slot]);
  function choose(i:number,j:number,ids:number[]=[]) {
    setShape(i);setPart(j);setSelected(ids);setTextureId('');setChannel(6);setPaint(undefined);
  }
  async function run(action:()=>void|Promise<void>) {
    if(locked)return;
    setBusy(true);setStatus('');
    try{await action();}catch(e){setStatus(e instanceof Error && ['joint','seam','size','external','dds'].includes(e.message)?e.message+'Error':'error');}
    finally{setBusy(false);}
  }
  function commit(next:MeshFile) {
    const cap=Math.min(16,Math.max(1,Math.floor(400000/next.shapes.reduce((n,a)=>n+a.vertices.length,0))));
    back.current=[...back.current,file].slice(-cap);forward.current=[];
    setDraft(next);setOriginal(false);setStatus('');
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
    if(paint)paint.last=undefined;
    stroke.current=null;
  }
  function pick(hit:Pick) {
    if(locked||original||pose.size)return;
    const a=file.shapes[hit.shape],b=a.parts[hit.part];
    if(painting){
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
      sculpt(target,target.parts[part],hit.point,measure*size/100,strength/100,rigging?'weights':smooth?'smooth':'inflate',mirror,joint);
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
      const current={asset:base.id,sourceHash:base.sourceHash,geometry:edits,changes:[]};
      const levels=linkedLevels();
      if(!await onAsset(model,levels.length?[current,...levels]:current))throw Error();
      setDraft(undefined);back.current=[];forward.current=[];
    }
    setStatus('staged');
  }
  const stem=leaf(base.id).replace(/\.[^.]+$/,'');
  const [checks,setChecks]=useState<{title:string;go?:()=>void}[]>([]);
  useEffect(()=>setChecks([]),[file,assets,textures,clip,properties,sync]);
  function linkedLevels(){
    if(!sync||!draft)return [];
    if(!initial)throw Error('lod');
    const levels=transferLevels(base,initial,file,data.files,assets);
    if(levels.length!==data.files.length-1)throw Error('lod');
    return levels;
  }
  function bundleChanges(){
    const levels=linkedLevels();
    const changes=assets.filter(a=>a.asset!==base.id&&!levels.some(level=>level.asset===a.asset));
    changes.push(...levels);
    const previous=assets.find(a=>a.asset===base.id);
    if(edits || previous) changes.push({asset:base.id,sourceHash:base.sourceHash,changes:previous?.changes??[],geometry:edits??undefined});
    return changes;
  }
  async function validate(){
    const results:typeof checks=[];
    const add=(title:string,go?:()=>void)=>results.push({title,go});
    let bundle:AssetChange[]|undefined;
    try{if(edits!==null)bundle=bundleChanges();}catch{add(t('tools.sync')+' · '+tr('error'));}
    for(const [i,a] of data.files.entries()){
      try{
        const next=a===base?file:resume(a,(bundle??assets).find(v=>v.asset===a.id)?.geometry);
        const count=issues(next,a).length;
        const invalid=next.joints.some(b=>b>=next.bones.length)||
          next.bones.some((bone,n)=>bone.parent< -1||bone.parent>=next.bones.length||bone.parent===n);
        add(leaf(a.id)+' · '+(invalid?tr('jointError'):count?tr('validation')+' '+count:'✓'),
          i!==lod&&!draft?()=>setLod(i):undefined);
      }catch{add(leaf(a.id)+' · '+tr('error'));}
    }
    const invalidImages=data.textures.filter(a=>{
      try{return atob(a.pixels).length!==a.thumbnailWidth*a.thumbnailHeight*4;}catch{return true;}
    });
    add(t('modelWorkspace.textures')+' · '+data.textures.length+' · '+(invalidImages.length?tr('error')+' '+invalidImages.length:'✓'),()=>inspect?.('textures'));
    const known=new Set(properties?.materials.flatMap(a=>a.fields.map(f=>f.material)));
    const used=new Set(file.shapes.flatMap(s=>s.parts.map(p=>p.material)));
    const available=[...used].filter(name=>known.has(name)).length;
    add(t('modelWorkspace.materials')+' · '+available+' / '+used.size,()=>inspect?.('materials'));
    for(const change of textures){
      const target=data.textures.find(t=>t.id===change.texture);
      add(leaf(change.texture)+' · '+(target?.editable&&target.sourceHash===change.sourceHash?'✓':tr('error')),()=>inspect?.('textures'));
    }
    for(const change of assets.filter(a=>a.changes.length)){
      const target=properties?.materials.find(a=>a.id===change.asset);
      const ok=target?.sourceHash===change.sourceHash&&change.changes.every(c=>target.fields.some(f=>f.key===c.key&&f.editable&&f.values.length===c.values.length));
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
      }catch{add(clip+' · '+tr('error'),()=>inspect?.('animation'));}
    }
    try{
      if(!bundle)throw Error();
      const output=await writeNative(paths,model,base.id,true,bundle,textures);
      if(!output.size)throw Error();
      add(tr('bundle')+' ✓');
    }catch{add(tr('bundle')+' · '+tr('error'));}
    setChecks(results);
  }
  async function native(bundle:boolean) {
    const changes=bundleChanges();
    download(bundle?stem+'.zip':leaf(base.id),await writeNative(paths,model,base.id,bundle,changes,textures));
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
  function option(k:string,active:boolean,change:(v:boolean)=>void){
    return <button type="button" aria-pressed={active} onClick={()=>change(!active)}>{tr(k)}</button>;
  }
  function number(k:string,n:number,change:(n:number)=>void,min=-10000,max=10000,step=.01){
    return <label>{tr(k)}<input type="number" value={n} min={min} max={max} step={step} onChange={e=>change(Math.max(min,Math.min(max,Number(e.target.value))))}/></label>;
  }
  function slider(k:string,n:number,change:(n:number)=>void,min=0,max=100){
    return <label>{tr(k)}<input type="range" min={min} max={max} value={n} onChange={e=>change(+e.target.value)}/><output>{n}</output></label>;
  }
  function options(list:string[],v:string,change:(v:string)=>void){
    return <div className="mesh-row">{list.map(k=><button type="button" key={k} aria-pressed={k===v} onClick={()=>change(k)}>{tr(k)}</button>)}</div>;
  }
  function input(name:string,accept:string,load:(f:File)=>Promise<void>){
    return <label className="mesh-input"><Upload size={14}/>{tr(name)}<input type="file" accept={accept} onChange={e=>{
      const f=e.target.files?.[0];e.target.value='';if(f)void run(()=>load(f));
    }}/></label>;
  }
  const brushes=<>
    {slider('radius',size,setSize,1,60)}
    {slider('strength',strength,setStrength,-100)}
    <div className="mesh-row">{option('mirror',mirror,setMirror)}{!rigging&&option('smooth',smooth,setSmooth)}</div>
  </>;
  const boneList=file.bones.map((b,i)=><option key={i} value={i}>{b.name}</option>);
  const controls=painting?paints?group.current.undo.length:paint?.history.length:back.current.length;
  const redo=painting?paints?group.current.redo.length:paint?.future.length:forward.current.length;
  return <div className="mesh-studio" hidden={mode==='paused'}>
    <div className="mesh-toolbar">
      <button type="button" title={tr('undo')} disabled={!controls||locked} onClick={()=>history(false)}><Undo2 size={16}/></button>
      <button type="button" title={tr('redo')} disabled={!redo||locked} onClick={()=>history(true)}><Redo2 size={16}/></button>
      <i/>{option('wire',wire,setWire)}{option('isolate',isolate,setIsolate)}
      {!painting&&option('original',original,setOriginal)}
      <span className="mesh-space"/>
      {!painting&&data.files.length>1&&<label><input type="checkbox" checked={sync} onChange={e=>setSync(e.target.checked)}/>{t('tools.sync')}</label>}
      {data.files.length>1&&<select aria-label={tr('file')} disabled={!!draft||changed||locked} value={lod} onChange={e=>setLod(+e.target.value)}>
        {data.files.map((f,i)=><option key={i} value={i}>{leaf(f.id)}</option>)}</select>}
      <button type="button" disabled={locked||!(painting?paint:draft)} onClick={()=>{
        if(painting){setPaint(undefined);setChanged(false);}
        else {setDraft(undefined);choose(0,0);setBone(0);setKey(undefined);back.current=[];forward.current=[];}
        setStatus('');setOriginal(false);
      }}>{tr('reset')}</button>
      <button type="button" className="primary-button" disabled={locked||(painting?(!changed||blocked):(!draft||!edits||edits.length>12000000))}
        onClick={()=>void run(save)}><Check size={15}/>{tr(painting?'stagePaint':'stage')}</button>
    </div>
    {mode!=='paused'&&<MeshViewport file={visible} shape={visible.shapes[shape]?shape:0} part={visible.shapes[shape]?.parts[part]?part:0}
      mode={mode} joint={joint} selected={original||painting||rigging||mode==='sculpt'?[]:selected} maps={maps} wire={wire} isolate={isolate}
      uv={isUv||painting&&flat} slot={slot} pose={pose} onPick={pick} onFinish={finish} revision={revision}/>}
    <fieldset className="mesh-panel" disabled={locked||original}>
      <h3><Box size={16}/>{tr(mode)}<ChevronDown size={14}/></h3>
      <select className="mesh-part" disabled={changed} aria-label={tr('part')} value={shape+'/'+part} onChange={e=>{
        const [i,j]=e.target.value.split('/').map(Number);choose(i,j);
      }}>{partList.map(a=><option key={a.id} value={a.id}>{a.name}</option>)}</select>
      <div className="mesh-numbers"><span>{selectionIds.length} {tr('vertices')}</span><span>{p.indices.length/3} {tr('faces')}</span></div>
      {!painting&&edits===null&&<p className="mesh-warning">{tr('projectOnly')}</p>}
      {edits&&edits.length>12000000&&<p className="mesh-warning">{tr('sizeError')}</p>}
      {(busy||status||!initial)&&<p role="status">{tr(!initial?'error':busy?'loading':status)}</p>}

      {(mode==='modeling'||isUv||expression)&&<>
        <h4>{tr('selection')} · {selected.length}</h4>
        {options(buttons,selection,setSelection)}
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
        {number('value',amount,setAmount)}
        {slider('falloff',radius,setRadius)}
        <button type="button" className="mesh-apply" disabled={!selected.length||isUv&&!s.slots.includes(slot)}
          onClick={()=>edit(a=>transform(a,selected,isUv?slot:0,tool,isUv?axis%2:axis,amount,radius*(isUv?1:measure)/100))}>{tr('apply')}</button>
        {mode==='modeling'&&<>
          <h4>{tr('topology')}</h4>
          <div className="mesh-row">{['extrude','merge','subdivide','separate','reduce'].map(k=>
            <button type="button" key={k} disabled={selected.length<2} onClick={()=>edit((a,b)=>topology(a,b,selected,k,amount),true)}>{tr(k)}</button>)}</div>
        </>}
        {isUv&&<>
          <div className="mesh-row">
            <button type="button" onClick={()=>edit((a,b)=>unwrap(a,b,slot,false))}>{tr('unwrap')}</button>
            <button type="button" onClick={()=>edit((a,b)=>unwrap(a,b,slot,true))}>{tr('pack')}</button>
            <button type="button" disabled={selected.length<3} onClick={()=>edit((a,b)=>topology(a,b,selected,'seam',0),true)}>{tr('seam')}</button>
          </div>
          <button type="button" onClick={()=>void run(()=>setUvChecks(inspectUv(s,p,slot)))}>{tr('checkUv')}</button>
          {uvChecks&&<div className="mesh-row">{(['overlap','stretched'] as const).map(k=><button type="button" key={k} onClick={()=>setSelected(uvChecks[k])}>
            {tr(k)} · {uvChecks[k].length}</button>)}</div>}
          <button type="button" onClick={()=>void run(async()=>download(stem+'.uv.png',await png(layout(s,p,slot,tex?.width??1024,tex?.height??1024,false))))}>
            <Download size={14}/>{tr('layoutPng')}</button>
        </>}
      </>}
      {mode==='sculpt'&&<><h4>{tr('brush')}</h4>{brushes}<p>{tr('sculptHint')}</p></>}
      {(rigging||expression)&&activeBone&&<>
        <h4>{tr('bone')}</h4>
        <select className="mesh-bone" aria-label={tr('bone')} value={bone} onChange={e=>{setBone(+e.target.value);setAngle(0);}}>{boneList}</select>
        {expression&&<div className="mesh-row">{file.bones.map((b,i)=>({b,i})).filter(({b})=>/jaw|eye|lid|lip|mouth|brow|tongue/i.test(b.name))
          .slice(0,14).map(({b,i})=><button type="button" key={i} aria-pressed={bone===i} onClick={()=>setBone(i)}>{b.name}</button>)}</div>}
        {slider('pose',angle,setAngle,-90,90)}
        <button type="button" onClick={()=>setAngle(0)}>{tr('rest')}</button>
        {rigging&&<>
          <h4>{tr('weights')}</h4>
          {joint>=0&&s.slots.includes(8)?<>
            {brushes}
            <div className="mesh-row">{['normalize','auto','mirror'].map(k=><button type="button" key={k}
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
          <p>{tr('projectOnly')}</p>
          <input aria-label={tr('name')} value={rename} maxLength={64} onChange={e=>setRename(e.target.value)}/>
          <label>{tr('parent')}<select value={parent} onChange={e=>setParent(+e.target.value)}><option value={-1}>/</option>{boneList.slice(0,bone)}</select></label>
          {number('value',amount,setAmount)}
          <div className="mesh-row">{['X','Y','Z'].map((k,i)=><button type="button" key={k} aria-pressed={axis===i} onClick={()=>setAxis(i)}>{k}</button>)}</div>
          <div className="mesh-row">
            <button type="button" disabled={!rename.trim()||file.bones.some((b,i)=>i!==bone&&b.name===rename)}
              onClick={()=>edit((_,__,f)=>{Object.assign(f.bones[bone],{name:rename,parent});})}>{tr('apply')}</button>
            <button type="button" onClick={()=>edit((_,__,f)=>{f.bones[bone].translation[axis]+=amount;})}>{tr('offset')}</button>
            <button type="button" disabled={!rename.trim()||file.bones.some(b=>b.name===rename)||file.bones.length>=512||file.joints.length>=512}
              onClick={()=>edit((_,__,f)=>{
                f.joints.push(f.bones.length);f.bones.push({...structuredClone(activeBone),parent:bone,name:rename,translation:[0,amount,0],rotation:[0,0,0,1],scale:[1,1,1]});
                setBone(f.bones.length-1);
              })}>{tr('add')}</button>
            <button type="button" disabled={bone===0||file.bones.some(b=>b.parent===bone)||file.shapes.some(a=>a.rigid===bone||
              a.vertices.some(v=>v.slice(8,12).some((j,i)=>file.joints[j]===bone&&v[12+i]>0)))}
              onClick={()=>edit((_,__,f)=>{
                f.bones.splice(bone,1);for(const b of f.bones)if(b.parent>bone)b.parent--;
                f.joints=f.joints.map(j=>j===bone?-1:j>bone?j-1:j);
                for(const a of f.shapes)if(a.rigid>bone)a.rigid--;setBone(0);
              })}>{tr('remove')}</button>
          </div>
        </details>
      </>}
      {painting&&<>
        <select aria-label={tr('texture')} disabled={changed} value={tex?.id??''} onChange={e=>{setTextureId(e.target.value);setPaint(undefined);}}>
          {data.textures.filter(a=>a.materials.includes(p.material)).map(a=><option key={a.id} value={a.id}>{leaf(a.id)}</option>)}
        </select>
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
            <div className="mesh-row">{['normal','roughness'].map(k=><button type="button" key={k}
              onClick={()=>void run(async()=>download(leaf(tex.id)+'_'+k+'.png',await png(adjust(paint.image,0,0,0,k))))}>
              <Download size={14}/>{t('tools.'+k)} PNG</button>)}</div>
          </details>}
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
            const next=await readNative(paths,model,base,f);
            commit(next);choose(0,0);setBone(0);
          })}
          <button type="button" disabled={edits===null} onClick={()=>void run(()=>native(false))}><Download size={14}/>{tr('file')}</button>
          <button type="button" disabled={edits===null} onClick={()=>void run(()=>native(true))}><Download size={14}/>{tr('bundle')}</button>
        </div>
        <h4>{tr('import')}</h4>
        {input('file','.glb,.gltf,.fbx,.dae,.obj,.kmesh',async f=>{
          if(f.size>96000000)throw Error('size');
          const loaded=/[.]kmesh$/i.test(f.name)?sourceParts(meshSchema.parse(JSON.parse(await f.text()).file)):await importMesh(f);
          setAssigned({});setSources(loaded);setSource(Math.max(0,matchParts(file,loaded)[partList.findIndex(a=>a.id===shape+'/'+part)]));
        })}
        {sources.length>0&&<>
          <select aria-label={tr('source')} value={source} onChange={e=>setSource(+e.target.value)}>
            {sources.map((o,i)=><option key={i} value={i}>{o.name||i+1}</option>)}
          </select>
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
              <div className="mesh-pairs">{partList.map((a,i)=><label key={a.id} title={a.name}>
                <span>{a.name}</span>
                {partList.length*sources.length<16000||a.id===shape+'/'+part?
                  <select value={matches[i]} onChange={e=>setAssigned({...assigned,[i]:+e.target.value})}>
                    <option value={-1}>{tr('skip')}</option>
                    {sources.map((o,n)=><option key={n} value={n}>{o.name||n+1}</option>)}
                  </select>:
                  <button type="button" onClick={()=>{const [si,pi]=a.id.split('/').map(Number);choose(si,pi);}}>
                    {sources[matches[i]]?.name??tr('skip')}
                  </button>}
              </label>)}</div>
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
          <button type="button" disabled={sources.length!==partList.length} onClick={()=>edit((_,__,f)=>{
            let n=0;
            for(const a of f.shapes)for(const b of a.parts)replacePart(f,a,b,sources[n++],fit,turn,weights);
          },true)}>{tr('replaceAll')}</button>
        </>}
        <h4>{tr('export')}</h4>
        <select aria-label={tr('format')} value={format} onChange={e=>setFormat(e.target.value)}>
          {['glb','gltf','fbx','obj','dae'].map(k=><option key={k} value={k}>{k.toUpperCase()}</option>)}
        </select>
        {option('single',single,setSingle)}
        {clip&&['glb','gltf','fbx'].includes(format)&&<p>{leaf(clip)}</p>}
        <button type="button" disabled={format==='fbx'&&!clip} onClick={()=>void run(output)}><Download size={14}/>{tr('export')}</button>
      </>}
      {mode==='validation'&&<>
        <button type="button" disabled={locked} onClick={()=>void run(validate)}>{t('tools.verify')}</button>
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
    <div className="mesh-footer"><span>{tr('navigation')}</span><span>{leaf(base.id)}</span></div>
  </div>;
}
