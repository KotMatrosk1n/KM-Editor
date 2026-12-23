/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { createPortal } from 'react-dom';
import { useEffect, useRef, useState } from 'react';
import { useLocalization } from '../../localization';
import { loadMesh, resume } from './mesh';
import { loadModelProperties, loadModelTextures, loadTextureSample, type ModelProperties, type TextureChange } from './modelTextureBridge';
import { loadRig } from './motionBridge';
import { blankLayer, mirror, type Rig, type Sheet } from './motion';
import { pin } from './motionRig';
import { createStage, type Actor } from './stageView';
import type { MotionProps } from './MotionEditor';
import type { Vector3 } from 'three';

type Entry = {id:string; name:string; species:number; form:number; gender:number; shiny:boolean; category:string};
export type StudioProps = {
  show: (value:boolean)=>void; surface: HTMLElement|null; catalog:Entry[]; textures:TextureChange[];
};
const actions = {idle:/battlewait|ba10|defaultwait|wait|idle/i,walk:/walk|run/i,attack:/attack|ba2[01]|buturi|tokusyu/i,
  damage:/damage|hit|ba3[01]/i,faint:/faint|_down|_die|ba4[01]/i};
const empty:Sheet={layers:[],markers:[]};

export function useStudioControls({model,catalog}:MotionProps){
  const [mode,setMode]=useState('');
  const [camera,setCamera]=useState(0), [light,setLight]=useState(0), [original,setOriginal]=useState(false);
  const [locks,setLocks]=useState<string[]>([]), [flip,setFlip]=useState(false), [path,setPath]=useState(true);
  const entry=catalog.find(m=>m.id===model);
  const other=catalog.find(m=>m.species===entry?.species && m.form===entry?.form && m.gender===entry?.gender && m.shiny!==entry?.shiny);
  const [peer,setPeer]=useState(other?.id??catalog.find(m=>m.id!==model&&m.category==='pokemon')?.id??model);
  const [choice,setChoice]=useState('');
  const [playing,setPlaying]=useState(true);
  const time=useRef(0), stage=useRef<ReturnType<typeof createStage> | undefined>(undefined);
  const [comparison,setComparison]=useState<{rig:Rig; layers:Sheet['layers']}>();
  const [primary,setPrimary]=useState(false);
  return {stage,time,comparison,setComparison,mode,setMode,camera,setCamera,light,setLight,original,setOriginal,locks,setLocks,flip,setFlip,path,setPath,peer,setPeer,choice,setChoice,playing,setPlaying,primary,setPrimary,entry};
}

export function MotionStudio(props: MotionProps & {controls:ReturnType<typeof useStudioControls>;rig:Rig;sheet:Sheet;update:(sheet:Sheet)=>void}) {
  const { rig, sheet, viewer, model, options, onOptions, paths, surface, show, catalog }=props;
  const {t}=useLocalization();
  const {mode,setMode,camera,setCamera,light,setLight,original,setOriginal,locks,setLocks,flip,setFlip,path,setPath,peer,setPeer,choice,setChoice,playing,setPlaying,primary,setPrimary,entry}=props.controls;
  const pair=mode==='pair';
  const [actors,setActors]=useState<Actor[]>([]), [clips,setClips]=useState<string[]>([]);
  const [error,setError]=useState(false), [residual,setResidual]=useState<number>();
  const canvas=useRef<HTMLCanvasElement>(null);
  const bone=options.bone??-1, name=rig.bones[bone]?.name, {stage,time,comparison}=props.controls;
  const frame=Math.min(rig.clip.frames-1,Math.round(viewer.position*rig.clip.rate));
  const appearance=JSON.stringify(props.assets?.filter(c=>c.geometry||c.changes.length));
  const key=JSON.stringify(['km.pose',paths.selectedGame,model]);
  const select=(i:number)=>{ void viewer.playback('pause'); onOptions({...options,bone:i}); };
  const state=useRef(()=>({} as ReturnType<Parameters<typeof createStage>[2]>));
  state.current=()=>({sheet:original?empty:sheet,frame,bone,path,camera,light,time:time.current,select,
    comparison:!original&&comparison?.layers===sheet.layers?comparison.rig:undefined,
    drag:(tip:number,target:Vector3)=>{
      if (props.disabled || original || locks.includes(rig.bones[tip].name)) return;
      try {
        const result=pin(rig,sheet,tip,frame,frame,undefined,target,locks);
        if (!result.keys.length) throw Error();
        const layer=blankLayer(rig.bones[tip].name.slice(0,64));
        layer.keys=result.keys;
        if (flip) layer.keys=[...layer.keys,...mirror(layer.keys,rig.bones.map(b=>b.name))
          .filter(k=>!locks.includes(k.bone)&&!layer.keys.some(a=>a.bone===k.bone))];
        props.update({...sheet,layers:[...sheet.layers,layer]});
        setResidual(result.residual); setError(false);
      } catch {setError(true);}
    }});
  useEffect(()=>{show(!!mode);return ()=>show(false);},[show,mode]);
  useEffect(()=>{
    if (!mode) return;
    let live=true;
    setActors([]);setError(false);
    async function actor(id:string, motion:Rig, edited:boolean, properties:ModelProperties):Promise<Actor> {
      const [mesh,textures]=await Promise.all([loadMesh(paths,id),loadModelTextures(paths,id)]);
      const base=mesh.files[0];
      const file=edited ? resume(base,props.assets?.find(c=>c.asset===base.id)?.geometry??props.assets?.find(c=>c.asset===base.descriptor?.id)?.geometry) : base;
      if (edited) for (const texture of textures) {
        const change=props.textures.find(c=>c.texture===texture.id);
        if(change) Object.assign(texture,await loadTextureSample(paths,id,texture,change.changes));
      }
      return {file,textures,rig:motion,properties,edits:edited?props.assets??[]:[]};
    }
    async function open(){
      const data=await loadModelProperties(paths,model);
      if (!live) return;
      const list=[await actor(model,rig,!original,data)];
      if(pair && live){
        const peerData=peer===model?data:await loadModelProperties(paths,peer);
        const ids=[...new Set(peerData.assets.filter(a=>/\.(gfbanm|tranm)$/i.test(a.id))
          .map(a=>a.id.split('/').pop()!.replace(/^pm\d+_\d+_\d+_/i,'').replace(/\.[^.]+$/,'')))];
        if(!live)return;
        setClips(ids);
        const id=choice&&ids.includes(choice)?choice:ids.find(c=>c===rig.clip.id)??ids.find(c=>actions.idle.test(c))??ids[0];
        if(!id) throw Error();
        list.push(await actor(peer,await loadRig(paths,peer,id),false,peerData));
      }
      if(live) {time.current=0;setActors(list);}
    }
    void open().catch(()=>{if(live)setError(true);});
    return ()=>{live=false;};
  },[mode,rig,peer,choice,original,model,paths,props.textures,appearance]);
  useEffect(()=>{
    if(!canvas.current||!actors.length||!mode||actors.length!==(pair?2:1))return;
    try {stage.current=createStage(canvas.current,actors,()=>state.current());}
    catch {setError(true);}
    return ()=>{stage.current?.dispose();stage.current=undefined;};
  },[actors,surface,mode]);
  useEffect(()=>{stage.current?.render();});
  useEffect(()=>{
    if(!pair||!playing||!actors.length)return;
    let last=performance.now(), handle=0;
    const tick=(now:number)=>{time.current+=Math.min(.1,(now-last)/1000);last=now;stage.current?.render();handle=requestAnimationFrame(tick);};
    handle=requestAnimationFrame(tick);
    return ()=>cancelAnimationFrame(handle);
  },[playing,pair,actors]);
  function preset(save:boolean){
    try {
      if(save)localStorage.setItem(key,JSON.stringify({locks,flip,path,name}));
      else {
        const v=JSON.parse(localStorage.getItem(key)??'null');
        setLocks(rig.bones.filter(b=>v.locks.includes(b.name)).map(b=>b.name));
        setFlip(!!v.flip);setPath(!!v.path);select(rig.bones.findIndex(b=>b.name===v.name));
      }
      setError(false);
    }catch{setError(true);}
  }
  const activeClips=primary?viewer.info?.clips??[]:clips;
  const chooseClip=primary?props.onAnimation:setChoice;
  const cycle=(id:string,values:string[],value:number,set:(i:number)=>void)=>
    <CatalogOptionInput site="motion-setting" label={t('tools.'+id)}
      value={value}
      options={values.map((v, value) => ({ value, label: t('tools.' + v) }))}
      onChange={choiceValue => set(+choiceValue)} />;
  return <>
    <div className="motion-controls">{['pose','pair'].map(k=><button type="button" key={k} aria-pressed={mode===k}
      onClick={()=>{setMode(mode===k?'':k);setOriginal(false);}}>{t('tools.'+k)}</button>)}</div>
    {mode && <>
      {surface && createPortal(<canvas aria-label={t('tools.'+mode)} ref={canvas}/>,surface)}
      {error?<PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('motion.error')} />:!actors.length?<small>{t('modelViewer.loading')}</small>:null}
      <div className="motion-controls">
        {cycle('camera',['front','left','right','field'],camera,setCamera)}
        {cycle('light',['day','sunset','night'],light,setLight)}
        <button type="button" aria-pressed={original} onClick={()=>setOriginal(!original)}>{t('modelWorkspace.originalReference')}</button>
      </div>
      {pair ? <>
        <CatalogOptionInput site="motion-peer" label={t('tools.pair')}
          value={peer}
          options={catalog.filter(m => m.category === 'pokemon' || m.id === model).map(m => ({
            value: m.id, label: [m.name, m.form, m.shiny ? '★' : '', m.gender].filter(Boolean).join(' ')
          }))}
          onChange={choiceValue => {setPeer(choiceValue);setChoice('');}} />
        <div className="motion-controls">
          <button type="button" aria-pressed={primary} onClick={()=>setPrimary(true)}>1. {entry?.name??model}</button>
          <button type="button" aria-pressed={!primary} onClick={()=>setPrimary(false)}>2. {catalog.find(m=>m.id===peer)?.name??peer}</button>
        </div>
        <CatalogOptionInput site="motion-clip" label={t('modelViewer.animation')}
          value={primary?rig.clip.id:actors[1]?.rig.clip.id??choice}
          options={activeClips.map(value => ({ value, label: value }))}
          onChange={chooseClip} />
        <div className="motion-controls">
          {Object.entries(actions).map(([key,re])=>{
            const id=activeClips.find(c=>re.test(c));
            return <button type="button" key={key} disabled={!id} onClick={()=>id&&chooseClip(id)}>{t('tools.'+key)}</button>;
          })}
          <button type="button" onClick={()=>setPlaying(!playing)}>{t(playing?'modelViewer.pause':'modelViewer.play')}</button>
          <button type="button" onClick={()=>{time.current=0;stage.current?.render();}}>{t('modelViewer.restart')}</button>
        </div>
        <small>{t('tools.simulation')}</small>
      </> : <>
        <small>{t('tools.drag')}</small>
        <div className="motion-controls">
          <button type="button" disabled={!name} aria-pressed={locks.includes(name)} onClick={()=>setLocks(locks.includes(name)?locks.filter(n=>n!==name):[...locks,name])}>{t('tools.lock')} {name}</button>
          <button type="button" aria-pressed={flip} onClick={()=>setFlip(!flip)}>{t('motion.mirror')}</button>
          <button type="button" aria-pressed={path} onClick={()=>setPath(!path)}>{t('tools.path')}</button>
          <button type="button" onClick={()=>preset(true)}>{t('motion.saveMap')}</button>
          <button type="button" onClick={()=>preset(false)}>{t('motion.loadMap')}</button>
        </div>
        {residual!==undefined&&<small>{t('tools.residual')} {residual.toPrecision(3)}</small>}
      </>}
    </>}
  </>;
}
