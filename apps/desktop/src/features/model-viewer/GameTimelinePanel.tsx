/* SPDX-License-Identifier: GPL-3.0-only */
import { useState } from 'react';
import { useLocalization } from '../../localization';
import { loadModelProperties, type ModelProperties } from './modelTextureBridge';
import type { MotionProps } from './MotionEditor';
import type { Project } from './motionBridge';
import { copyCues, gameRows, lane, moveCues } from './gameTimeline';
import { buildChanges, leaf } from './resourceEdits';
import { numeric } from './WorkshopFields';

export function GameTimeline({paths,model,assets,saved,viewer,rig,disabled,onAnimation,onStage,go,frame,audio,particle,onError}:
  MotionProps & {rig:Project['rig'];go:(frame:number)=>void;frame:number;audio?:number;particle?:number;onError:()=>void}) {
  const {t}=useLocalization(),tr=(k:string)=>t('workshop.'+k);
  const [data,setData]=useState<ModelProperties>();
  const [id,setId]=useState(rig.id.replace(/\.tranm$/i,'.traef'));
  const [selected,setSelection]=useState<number[]>([]);
  const [delta,setDelta]=useState(0),[scale,setScale]=useState(100);
  const [busy,setBusy]=useState(false);
  const [copy,setCopy]=useState(false);
  const [target,setTarget]=useState('');
  const [staged,setStaged]=useState(false);
  const files=(data?.structures??[]).filter(f=>f.events.length&&f.frames>0);
  const file=files.find(f=>f.id===id)??files[0];
  const prior=assets??saved;
  const asset=prior.find(c=>c.asset===file?.id);
  const rows=file?gameRows(file,data?.structures??[],asset):[];
  const selection=selected.filter(i=>rows[i]);
  const targets=copy?files.filter(f=>f.id.split('.').pop()===file.id.split('.').pop()):[];
  const destination=targets.find(f=>f.id===target)??file;
  const current=file?.id===rig.id.replace(/\.tranm$/i,'.traef');
  const clip=viewer.info?.clips.find(name=>leaf(file?.id??'').replace(/\.[^.]+$/,'').endsWith(name));
  function reset(){
    setStaged(false);setSelection([]);setDelta(0);setScale(100);setCopy(false);setTarget('');
  }
  function toggle(i:number){
    setStaged(false);setSelection(selection.includes(i)?selection.filter(n=>n!==i):[...selection,i]);
    if(current&&rows[i].start<rig.clip.frames)go(rows[i].start);
  }
  const anchor=Math.min(...selection.map(i=>rows[i].start));
  const sync=selection.length===1?({audio,particles:particle,camera:undefined,trigger:undefined})[lane(rows[selection[0]].cue.name)]:undefined;
  function plan(){
    if(!file||!data||!selection.length||(file===destination&&!delta&&scale===100))return;
    try {
      const requests=copy?copyCues(data,file,destination,rows,selection,delta,scale/100):
        moveCues(file,rows,selection,delta,scale/100);
      return {requests,changes:buildChanges(data,prior,requests)};
    } catch { return; }
  }
  const batch=plan();
  async function apply(){
    if(busy||!batch)return;
    setBusy(true);
    try {
      if(!await onStage(model,batch.changes))throw Error('stage');
      reset();setStaged(true);
    } catch {onError();} finally {setBusy(false);}
  }
  if(!data)return <button type="button" disabled={busy} onClick={()=>{
    setBusy(true);void loadModelProperties(paths,model).then(setData).catch(onError).finally(()=>setBusy(false));
  }}>{tr('events')}</button>;
  if(!file)return <small>{tr('noEvents')}</small>;
  return <fieldset className="km-native-events" disabled={busy||disabled}>
    <strong>{tr('native')}</strong>
    <select aria-label={tr('native')} value={file.id} onChange={e=>{reset();setId(e.target.value);}}>
      {files.map(f=><option key={f.id} value={f.id}>{leaf(f.id)} · {f.events.length}</option>)}
    </select>
    {!current&&clip&&<button type="button" onClick={()=>onAnimation(clip)}>{clip}</button>}
    <div className="km-cue-tracks">
      {[...new Set(rows.map(r=>lane(r.cue.name)))].map(kind=><div key={kind} data-lane={kind}>
        {rows.map((r,i)=>lane(r.cue.name)===kind&&<button type="button" key={i} title={r.cue.name+' · '+r.start}
          aria-label={r.cue.name+' · '+r.start} aria-pressed={selection.includes(i)} onClick={()=>toggle(i)}
          style={{left:100*r.start/file.frames+'%',width:100*(r.end-r.start)/file.frames+'%'}}/>)}
        {current&&<i style={{left:100*frame/file.frames+'%'}}/>}
      </div>)}
    </div>
    <div className="km-cues">
      {rows.map((r,i)=>{
        const edit=batch?.requests[selection.indexOf(i)]?.op;
        return <label key={i} title={r.cue.detail??''}>
          <input type="checkbox" checked={selection.includes(i)} onChange={()=>toggle(i)}/>
          <span>{r.replaceCopy!==undefined&&'+ '}{r.start} → {r.end} · {r.cue.name} {edit&&<b>{' ('+edit.start+' → '+edit.end+')'}</b>}</span>
        </label>;
      })}
    </div>
    <div className="motion-controls">
      <label><input type="checkbox" checked={selection.length===rows.length} onChange={e=>{
        reset();if(e.target.checked)setSelection(rows.map((_,i)=>i));
      }}/>{tr('group')}</label>
      {numeric('Δ '+t('modelWorkspace.frame'),delta,setDelta,-file.frames,destination.frames)}
      {numeric(t('motion.scale')+' %',scale,setScale,1,1000)}
      {selection.length>0&&current&&<button type="button" onClick={()=>setDelta(frame-anchor)}>{tr('atFrame')}</button>}
      {sync!==undefined&&current&&<button type="button" onClick={()=>setDelta(sync-anchor)}>{tr('align')}</button>}
      <label><input type="checkbox" checked={copy} onChange={e=>setCopy(e.target.checked)}/>{tr('duplicate')}</label>
      {copy&&<label className="km-target-clip">{tr('targetClip')}
        <select value={destination.id} onChange={e=>setTarget(e.target.value)}>
          {targets.map(f=><option key={f.id} value={f.id}>{leaf(f.id)} · {f.frames}</option>)}
        </select>
      </label>}
      <button type="button" disabled={!batch} onClick={()=>void apply()}>{tr('stageEvents')}</button>
    </div>
    {selection.length>0&&!batch&&(file!==destination||delta!==0||scale!==100)&&<small role="alert">{tr('eventLimit')}</small>}
    {staged&&<small role="status">{tr('eventsStaged')}</small>}
  </fieldset>;
}
