/* SPDX-License-Identifier: GPL-3.0-only */
import { TimelinePosition } from './TimelinePosition';
import { useMemo, type ReactNode } from 'react';
import { useLocalization } from '../../localization';
import { gameRows } from './gameTimeline';
import type { MotionProps } from './MotionEditor';
import type { Project } from './motionBridge';

type Entry = {start:number;end?:number;name:string;activate:()=>void;color?:string};
type LaneProps = Pick<MotionProps,'assets'|'properties'|'options'|'onOptions'|'revealInspector'> & {
  project:Project;frame:number;go:(at:number)=>void;offset:number;peaks?:number[];
  open:(kind:'particles'|'camera'|'audio'|'strips'|'events',index:number)=>void;
};

export function ModelLanes({project,frame,go,offset,peaks,properties,assets,open,options,onOptions,revealInspector}:LaneProps){
  const {t}=useLocalization();
  const {rig,sheet}=project;
  const {frames}=rig.clip;
  const keys=useMemo(()=>{
    const byFrame=new Map<number,string>();
    for(const layer of sheet.layers){
      if(layer.muted)continue;
      for(const k of layer.keys)if(!byFrame.has(k.frame)||k.bone===rig.bones[options.bone??-1]?.name)byFrame.set(k.frame,k.bone);
    }
    return Array.from(byFrame);
  },[sheet.layers,rig.bones,options.bone]);
  const native=useMemo(()=>{
    const id=rig.id.replace(/\.tranm$/i,'.traef');
    const files=properties?.structures??[];
    const file=files.find(item=>item.id===id&&item.frames>0&&item.events.length);
    return file?gameRows(file,files,assets?.find(a=>a.asset===file.id)):[];
  },[properties,assets,rig.id]);
  const wave=useMemo(()=>{
    if(!peaks)return;
    const stride=Math.max(1,Math.ceil(frames/800));
    let path='';
    for(let i=0;i<Math.min(peaks.length,frames-offset);i+=stride){
      const peak=Math.max(...peaks.slice(i,i+stride));
      path+='M'+(i+offset)+' '+(1-peak)+'v'+2*peak;
    }
    return <svg viewBox={'0 0 '+frames+' 2'} preserveAspectRatio="none" aria-hidden="true">
      <path d={path} stroke="currentColor" strokeWidth={stride} />
    </svg>;
  },[peaks,frames,offset]);
  const track=(title:string,entries:Entry[],activate:()=>void,extra?:ReactNode)=>
    <div className="desk-lane">
      <button type="button" title={title} onClick={activate}>{title}</button>
      <div onClick={event=>{
        const box=event.currentTarget.getBoundingClientRect();
        go(Math.floor((event.clientX-box.x)*frames/box.width));
      }}>
        {extra}
        {entries.map((entry,i)=><TimelinePosition key={i} left={100*entry.start/frames+'%'} color={entry.color}
          width={entry.end===undefined?undefined:100*(entry.end-entry.start)/frames+'%'}>
          <button type="button" title={entry.name+' · '+entry.start}
            aria-label={entry.name+' · '+entry.start} data-span={entry.end!==undefined}
            onClick={event=>{event.stopPropagation();go(entry.start);entry.activate();}} />
        </TimelinePosition>)}
        <i style={{left:100*frame/frames+'%'}}/>
      </div>
    </div>;
  const editKeys=()=>{
    revealInspector?.();
    requestAnimationFrame(()=>document.querySelector('.motion-editor .motion-axes')?.scrollIntoView({block:'center'}));
  };
  return <div className="desk-lanes">
    <div className="desk-lane">
      <output>{t('modelWorkspace.frame')} {frame}</output>
      <input type="range" aria-label={t('modelViewer.position')} min={0} max={frames-1} value={frame} onChange={e=>go(+e.target.value)}/>
    </div>
    {track(t('workshop.strips'),(sheet.strips??[]).map((strip,i)=>({
      start:strip.start,end:strip.end+1,name:strip.clip,activate:()=>open('strips',i)
    })),()=>open('strips',0))}
    {track(t('motion.editKeys'),keys.map(([start,name])=>({start,name,activate:()=>{
      const bone=rig.bones.findIndex(b=>b.name===name);
      if(bone>=0)onOptions({...options,bone,skeleton:true});
      editKeys();
    }})),editKeys)}
    {track(t('workshop.native'),native.map((r,i)=>({
      start:r.start,end:r.end,name:r.cue.name,activate:()=>open('events',i)
    })),()=>open('events',-1))}
    <small>{t('desk.preview')}</small>
    {track(t('workshop.audio'),[],()=>open('audio',0),wave)}
    {track(t('workshop.particles'),(sheet.effects??[]).map((e,i)=>({
      start:e.start,end:e.end+1,name:e.bone,color:e.color,activate:()=>open('particles',i)
    })),()=>open('particles',-1))}
    {track(t('tools.camera'),(sheet.shots??[]).map(k=>({
      start:k.frame,name:t('tools.camera'),activate:()=>open('camera',0)
    })),()=>open('camera',0))}
  </div>;
}
