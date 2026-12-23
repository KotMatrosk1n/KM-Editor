/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useRef, useState } from 'react';
import { useLocalization } from '../../localization';
import type { useStudioControls } from './MotionStudio';
import type { MotionProps } from './MotionEditor';
import { shotsSchema, type Sheet } from './motion';
import { download, type Project } from './motionBridge';
import { cameraPose } from './stageView';
import { coords, numeric } from './WorkshopFields';
import { GameTimeline } from './GameTimelinePanel';

type Shot = NonNullable<Sheet['shots']>[number];
type Effect = NonNullable<Sheet['effects']>[number];

export function CueStudio(props:MotionProps & {
  studio:ReturnType<typeof useStudioControls>; project:Project; frame:number; update:(s:Sheet)=>void; onError:()=>void;
}){
  const {project,viewer,frame:position,studio,options,update,onError}=props;
  const {t}=useLocalization(),tr=(k:string)=>t('workshop.'+k);
  const {sheet,rig}=project, {rate,frames}=rig.clip;
  const [audio,setAudio]=useState<{buffer:AudioBuffer;peaks:number[]}>();
  const pair=studio.mode==='pair';
  const [sceneFrame,setSceneFrame]=useState(0);
  const frame=pair?sceneFrame:position;
  const [offset,setOffset]=useState(0);
  const [selected,setSelected]=useState(-1);
  const context=useRef<AudioContext|null>(null);
  const pending=useRef<File|null>(null);
  const player=useRef<{source:AudioBufferSourceNode;start:number;speed:number}|null>(null);
  const shots=sheet.shots??[],effects=sheet.effects??[],fx=effects[selected];
  const pose=cameraPose(shots,frame);
  const shot:Shot=shots.find(k=>k.frame===frame)??(pose
    ?{frame,pitch:pose.pitch*180/Math.PI,yaw:pose.yaw*180/Math.PI,zoom:pose.zoom,target:pose.target.toArray()}
    :{frame,pitch:8,yaw:0,zoom:1,target:[0,0,0]});
  const record=(patch:Partial<Shot>)=>update({...sheet,shots:[...shots.filter(k=>k.frame!==frame),{...shot,...patch}].sort((a,b)=>a.frame-b.frame)});
  const tune=(patch:Partial<Effect>)=>update({...sheet,effects:effects.map((e,i)=>i===selected?{...e,...patch}:e)});
  function stopAudio(){
    const current=player.current;
    if(!current)return;
    player.current=null;
    current.source.stop();
    current.source.disconnect();
  }
  useEffect(()=>()=>{
    pending.current=null;
    stopAudio();
    void context.current?.close();
    context.current=null;
  },[]);
  useEffect(()=>stopAudio,[audio]);
  useEffect(()=>{
    const ctx=context.current;
    if(!ctx||!audio)return;
    const sync=(frame:number,playing:boolean)=>{
      const time=(frame-offset)/rate;
      const speed=pair?1:viewer.settings?.speed??1;
      if(!playing||!(speed>0)||time<0||time>=audio.buffer.duration){stopAudio();return;}
      const current=player.current;
      if(current&&current.speed===speed&&Math.abs((ctx.currentTime-current.start)*speed-time)<=.09)return;
      stopAudio();
      const source=ctx.createBufferSource();
      source.buffer=audio.buffer;
      source.playbackRate.value=speed;
      source.connect(ctx.destination);
      if(ctx.state==='suspended')void ctx.resume().catch(()=>{});
      const now=ctx.currentTime;
      source.start(now,time);
      player.current={source,start:now-time/speed,speed};
    };
    if(!pair){sync(viewer.position*rate,viewer.playing);return;}
    const tick=()=>sync((studio.time.current*rate)%frames,studio.playing);
    tick();
    const timer=setInterval(tick,40);
    return ()=>clearInterval(timer);
  },[audio,viewer.position,viewer.playing,viewer.settings?.speed,offset,rate,frames,pair,studio.time,studio.playing]);
  useEffect(()=>{
    if(!pair)return;
    const tick=()=>setSceneFrame(Math.floor(studio.time.current*rate+1e-7)%frames);
    tick();
    const timer=setInterval(tick,60);
    return ()=>clearInterval(timer);
  },[pair,studio.time,rate,frames]);
  async function read(file:File,camera=false){
    if(file.size>32000000)throw Error();
    if(camera){
      const keys=shotsSchema.parse(JSON.parse(await file.text())).sort((a,b)=>a.frame-b.frame);
      if(keys.some((k,i)=>k.frame>=frames||k.frame===keys[i-1]?.frame))throw Error();
      update({...sheet,shots:keys});return;
    }
    const ctx=(context.current??=new AudioContext());
    pending.current=file;
    try{
      const buffer=await ctx.decodeAudioData(await file.arrayBuffer());
      if(pending.current!==file)return;
      const channels=Array.from({length:buffer.numberOfChannels},(_,i)=>buffer.getChannelData(i));
      const peaks=Array.from({length:frames},(_,i)=>{
        let max=0;
        for(let j=Math.floor(i*buffer.sampleRate/rate);j<Math.min(buffer.length,(i+1)*buffer.sampleRate/rate);j++)
          for(const channel of channels)max=Math.max(max,Math.abs(channel[j]));
        return max;
      });
      setAudio({buffer,peaks});
    }catch(error){
      if(pending.current===file)throw error;
    }finally{
      if(pending.current===file)pending.current=null;
    }
  }
  const input=(camera:boolean)=><label>{camera?t('motion.import'):tr('audio')}
    <input type="file" accept={camera?'.json':'audio/*'} onChange={e=>{
      const file=e.target.files?.[0];e.target.value='';if(file)void read(file,camera).catch(onError);
    }}/></label>;
  function go(f:number){
    f=Math.min(frames-1,Math.max(0,Math.round(f)));
    if(pair){studio.setPlaying(false);studio.time.current=f/rate;studio.stage.current?.render();setSceneFrame(f);}
    else void viewer.playback('seek',f/rate);
  }
  return <>
    <small>{tr('preview')}</small>
    <div className="motion-controls">
      {['pose','pair'].map(mode=><button type="button" key={mode} aria-pressed={studio.mode===mode}
        onClick={()=>{studio.setMode(studio.mode===mode?'':mode);studio.setOriginal(false);}}>{t('tools.'+mode)}</button>)}
      {pair&&<button type="button" onClick={()=>studio.setPlaying(!studio.playing)}>{t(studio.playing?'modelViewer.pause':'modelViewer.play')}</button>}
      <output>{t('modelWorkspace.frame')} {frame}</output>
      <input type="range" aria-label={t('modelWorkspace.frame')} min={0} max={frames-1} value={frame} onChange={e=>go(+e.target.value)}/>
    </div>
    <div className="motion-controls">{input(false)}
      {audio&&numeric(t('modelWorkspace.rangeStart'),offset,setOffset,0,frames-1)}
    </div>
    {audio&&<div className="km-wave" onClick={e=>{
      const rect=e.currentTarget.getBoundingClientRect();go(Math.floor((e.clientX-rect.left)/rect.width*frames));
    }}>{audio.peaks.slice(0,frames-offset).map((p,i)=><i key={i} style={{left:(i+offset)*100/frames+'%',height:Math.max(1,p*100)+'%',width:100/frames+'%'}}/>)}
      <b style={{left:frame*100/frames+'%'}}/></div>}
    {(shots.length>0||effects.length>0)&&<div className="km-cue-tracks">
      {shots.length>0&&<div>{shots.map(k=><button key={k.frame} type="button" title={t('tools.camera')+' · '+k.frame}
        style={{left:100*k.frame/frames+'%'}} onClick={()=>go(k.frame)}/>)}</div>}
      {effects.map((e,i)=><div key={i}><button type="button" title={e.bone+' · '+e.start+' → '+e.end}
        style={{left:100*e.start/frames+'%',width:100*(e.end-e.start+1)/frames+'%',background:e.color}}
        onClick={()=>{setSelected(i);go(e.start);}}/></div>)}
      <i style={{left:100*frame/frames+'%'}}/>
    </div>}
    <details><summary>{t('tools.camera')} · {shots.length}</summary>
      <div className="motion-controls">
        <select value={shots.some(k=>k.frame===frame)?frame:-1} onChange={e=>go(+e.target.value)} aria-label={t('modelWorkspace.frame')}>
          <option value={-1} disabled>{t('modelWorkspace.frame')} {frame}</option>
          {shots.map(k=><option key={k.frame}>{k.frame}</option>)}
        </select>
        {numeric('Y °',shot.yaw,yaw=>record({yaw}),-720,720,.5)}
        {numeric('X °',shot.pitch,pitch=>record({pitch}),-89,89,.5)}
        {numeric('×',shot.zoom,zoom=>record({zoom}),.05,20,.05)}
        {coords(tr('target'),shot.target,target=>record({target}))}
        <button type="button" onClick={()=>record({})}>{t('motion.key')}</button>
        <button type="button" onClick={()=>update({...sheet,shots:shots.filter(k=>k.frame!==frame)})}>{t('motion.delete')}</button>
        {input(true)}
        <button type="button" onClick={()=>download('camera.json',new Blob([JSON.stringify(shots)]))}>{t('motion.export')}</button>
      </div>
    </details>
    <details><summary>{tr('particles')} · {effects.length}</summary>
      <div className="motion-controls">
        <button type="button" onClick={()=>{setSelected(effects.length);update({...sheet,effects:[...effects,{start:frame,
          end:Math.min(frames-1,frame+Math.round(rate/2)),color:'#ffbd48',bone:rig.bones[options.bone??0]?.name??rig.bones[0].name,offset:[0,0,0]}]});}}>{tr('add')}</button>
        <select aria-label={tr('particles')} value={selected} onChange={e=>{setSelected(+e.target.value);go(effects[+e.target.value].start);}}>
          <option value={-1} disabled>{tr('particles')}</option>
          {effects.map((e,i)=><option value={i} key={i}>{e.start} · {e.bone}</option>)}
        </select>
        {fx&&<>
          <select aria-label={tr('target')} value={fx.bone} onChange={e=>tune({bone:e.target.value})}>{rig.bones.map(b=><option key={b.name}>{b.name}</option>)}</select>
          <input type="color" value={fx.color} onChange={e=>tune({color:e.target.value})}/>
          {numeric(t('modelWorkspace.rangeStart'),fx.start,start=>tune({start}),0,fx.end)}
          {numeric(t('modelWorkspace.rangeEnd'),fx.end,end=>tune({end}),fx.start,frames-1)}
          {coords('Δ',fx.offset,offset=>tune({offset}))}
          <button type="button" onClick={()=>{update({...sheet,effects:effects.filter((_,i)=>i!==selected)});setSelected(-1);}}>{t('motion.delete')}</button>
        </>}
      </div>
    </details>
    <GameTimeline {...props} frame={frame} go={go} rig={rig} audio={audio ? offset : undefined} particle={fx?.start}/>
  </>;
}
