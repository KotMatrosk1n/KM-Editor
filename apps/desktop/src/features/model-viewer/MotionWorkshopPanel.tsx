/* SPDX-License-Identifier: GPL-3.0-only */
import { useRef, useState, type ReactNode } from 'react';
import { useLocalization } from '../../localization';
import type { useStudioControls } from './MotionStudio';
import type { MotionProps } from './MotionEditor';
import { bake, blankLayer, editableBone, sheetSchema, type Sheet } from './motion';
import { encodedMotion, loadRig, type Project } from './motionBridge';
import { comparePoses, emptySheet, generateControls, mixStrips, solveControls, type Control, type Source, type Strip } from './motionWorkshop';
import type { AssetChange } from './modelTextureBridge';
import { CueStudio } from './CueStudio';
import './workshop.css';

import { numeric, coords } from './WorkshopFields';
export function MotionWorkshop(props:MotionProps & {studio:ReturnType<typeof useStudioControls>;project:Project; update:(s:Sheet,group?:string)=>void; library:Project[];change?:AssetChange}) {
  const {studio,project,update,library,viewer,model,paths,change}=props;
  const {rig,sheet}=project;
  const {t}=useLocalization(),tr=(k:string)=>t('workshop.'+k);
  const [tab,setTab]=useState('strips'), [row,setRow]=useState(0), [busy,setBusy]=useState(false);
  const [error,setError]=useState(false), [residual,setResidual]=useState<number>();
  const grab=useRef({x:0,group:""});
  const [checked,setReport]=useState<ReturnType<typeof comparePoses>&{rig:Project['rig'];layers:Sheet['layers'];timing:Sheet['timing']}>();
  const report=checked?.layers===sheet.layers&&checked.timing===sheet.timing?checked:undefined;
  const [source,setSource]=useState(rig.clip.id);
  const strips=sheet.strips??[],controls=sheet.controls??[];
  const last=rig.clip.frames-1, frame=Math.min(last,Math.round(viewer.position*rig.clip.rate));
  const index=props.options.bone??-1;
  const name=rig.bones[index]&&editableBone(rig,index)?rig.bones[index].name:rig.bones.find((_,i)=>editableBone(rig,i))?.name;
  const current=strips[row],control=controls[row];
  const clips=Array.from(new Set([rig.clip.id,...viewer.info?.clips??[]]));
  const shelf=library.filter(p=>p.model===model && p.game===project.game);
  const button=(text:string,click:()=>void,disabled=false)=><button type="button" disabled={disabled} onClick={click}>{text}</button>;
  function save(next:Sheet,group?:string) {
    try{sheetSchema.parse(next);update(next,group);setReport(undefined);setError(false);}
    catch{setError(true);}
  }
  function patch(delta:Partial<Strip>,group?:string){save({...sheet,strips:strips.map((s,i)=>row===i?{...s,...delta}:s)},group);}
  function tune(delta:Partial<Control>){save({...sheet,controls:controls.map((s,i)=>row===i?{...s,...delta}:s)});}
  const range=(s:Control|Strip,edit:(v:Partial<Strip&Control>)=>void,all=false)=><>
    <select aria-label={t('tools.region')} value={s.bone} onChange={e=>edit({bone:e.target.value})}>
      {all&&<option value="">{t('tools.all')}</option>}
      {rig.bones.map((b,i)=>editableBone(rig,i)&&<option key={i}>{b.name}</option>)}
    </select>
    {numeric(t('modelWorkspace.rangeStart'),s.start,start=>edit({start}),0,s.end)}
    {numeric(t('modelWorkspace.rangeEnd'),s.end,end=>edit({end}),s.start,last)}
  </>;
  async function run(fn:()=>Promise<void>){
    if(busy)return;
    setBusy(true);setError(false);
    try{await fn();}catch{setError(true);}finally{setBusy(false);}
  }
  function append(next:Sheet){
    if(!bake(rig,{...next,signals:undefined}))throw Error();
    save(next);
  }
  async function blend(){
    const map=new Map<string,Source>();
    for(const {clip} of strips){
      if(map.has(clip))continue;
      const entry=shelf.find(p=>'@'+p.libraryId===clip);
      if(!entry&&clip.startsWith('@'))throw Error('library');
      map.set(clip,entry??{rig:clip===rig.clip.id?rig:await loadRig(paths,model,clip),sheet:emptySheet()});
    }
    const layers=sheet.layers.filter(l=>l.generated!=='strips');
    const keys=mixStrips(rig,{...sheet,layers},map);
    append({...sheet,layers:[...layers,{...blankLayer(tr('strips')),generated:'strips',keys}]});
  }
  function track(s:Strip,i:number){
    const text=shelf.find(p=>'@'+p.libraryId===s.clip)?.rig.clip.id??s.clip;
    return <div className="km-track" key={i}><button type="button" aria-pressed={i===row} title={text} style={{
      marginLeft:s.start/(last+1)*100+'%',width:(1+s.end-s.start)/(last+1)*100+'%',
      backgroundImage:'linear-gradient(to right,transparent, var(--km-bar) '+Math.min(50,s.fade/(s.end-s.start+1)*100)+'%,var(--km-bar) '+Math.max(50,100-s.fade/(s.end-s.start+1)*100)+'%,transparent)'
    }} onClick={()=>setRow(i)} onPointerDown={e=>{setRow(i);grab.current={x:e.clientX-e.currentTarget.getBoundingClientRect().left,group:crypto.randomUUID()};e.currentTarget.setPointerCapture(e.pointerId);}}
      onPointerMove={e=>{if(e.buttons===1&&e.currentTarget.hasPointerCapture(e.pointerId)){
        const rect=e.currentTarget.parentElement!.getBoundingClientRect(),width=s.end-s.start;
        const start=Math.min(last-width,Math.max(0,Math.round((e.clientX-rect.left-grab.current.x)/rect.width*(last+1))));
        if(start!==s.start)patch({start,end:start+width},grab.current.group);
      }}}>{text}</button></div>;
  }
  const wrap=(children:ReactNode)=><div className="motion-controls">{children}</div>;
  return <details className="km-workshop"><summary>{tr('title')}</summary>
    <fieldset disabled={busy}>
      {wrap(<select value={tab} aria-label={tr('title')} onChange={e=>{setTab(e.target.value);setRow(0);setError(false);}}>
        {['strips','rig','cues','verify'].map(k=><option key={k} value={k}>{tr(k)}</option>)}
      </select>)}
      {tab==='strips'&&<>
        {wrap(<><select value={source} aria-label={tr('strips')} onChange={e=>setSource(e.target.value)}>
          {clips.map(c=><option key={c}>{c}</option>)}
          {shelf.map((p,i)=><option key={i} value={'@'+p.libraryId}>{t('motion.files')} {i+1} · {p.rig.clip.id}</option>)}
        </select>{button(tr('add'),()=>{setRow(strips.length);save({...sheet,strips:[...strips,{clip:source,start:frame,end:last,
          cycles:1,weight:1,bone:'',reverse:false,ease:false,fade:0}]});},strips.length>=64)}</>)}
        {strips.map(track)}
        {current&&wrap(<>{range(current,patch,true)}
          {numeric(t('tools.fade'),current.fade,fade=>patch({fade}),0,last)}
          {numeric(t('motion.weight'),current.weight,weight=>patch({weight}),0,1,.05)}
          {numeric(tr('cycles'),current.cycles,cycles=>patch({cycles}),.01,32,.1)}
          <label><input type="checkbox" checked={current.reverse} onChange={()=>patch({reverse:!current.reverse})}/>{t('motion.reverse')}</label>
          <label><input type="checkbox" checked={current.ease} onChange={()=>patch({ease:!current.ease})}/>{t('tools.ease')}</label>
          {current.ease&&<>
            {numeric(tr('lead'),current.easeIn??0,easeIn=>patch({easeIn}),0,1,.05)}
            {numeric(tr('tail'),current.easeOut??1,easeOut=>patch({easeOut}),0,1,.05)}
          </>}
          {button(t('mesh.remove'),()=>{save({...sheet,strips:strips.filter((_,i)=>i!==row)});setRow(0);})}
          {button(tr('blend'),()=>void run(blend))}
        </>)}
      </>}
      {tab==='rig'&&<>
        {wrap(<>{button(tr('generate'),()=>{setRow(0);save({...sheet,controls:generateControls(rig)});},!!controls.length)}
          {button(tr('add'),()=>{if(!name)return;setRow(controls.length);save({...sheet,controls:[...controls,{kind:'FK',bone:name,
            axis:2,amount:10,cycles:1,phase:30,mirror:false,start:frame,end:last,usePole:false,pole:[0,0,1],target:[0,0,0]}]});},!name||controls.length>=64)}
          {controls.length>0&&<select aria-label={tr('rig')} value={row} onChange={e=>setRow(+e.target.value)}>
            {controls.map((c,i)=><option key={i} value={i}>{i+1} · {c.bone} · {c.kind==='IK'||c.kind==='FK'?c.kind:tr(c.kind)}</option>)}
          </select>}</>)}
        {control&&wrap(<>
          <select aria-label={tr('rig')} value={control.kind} onChange={e=>tune({kind:e.target.value as Control['kind']})}>
            {['IK','FK','wave','limit'].map(k=><option key={k} value={k}>{k==='IK'||k==='FK'?k:tr(k)}</option>)}
          </select>
          {range(control,tune)}
          {control.kind==='IK'?<>
            {coords(tr('target'),control.target,target=>tune({target}))}
            <label><input type="checkbox" checked={control.usePole} onChange={()=>tune({usePole:!control.usePole})}/>{tr('pole')}</label>
            {control.usePole&&coords(tr('pole'),control.pole,pole=>tune({pole}))}
          </>:<>
            <select value={control.axis} aria-label={tr('rig')} onChange={e=>tune({axis:+e.target.value})}>
              {['X','Y','Z'].map((k,i)=><option key={k} value={i}>{k}</option>)}
            </select>
            {numeric('°',control.amount,amount=>tune({amount}),-180,180,.5)}
            {control.kind==='wave'&&<>
              {numeric(tr('cycles'),control.cycles,cycles=>tune({cycles}),0,32,.25)}
              {numeric(tr('phase'),control.phase,phase=>tune({phase}),-360,360)}
            </>}
          </>}
          <label><input type="checkbox" checked={control.mirror} onChange={()=>tune({mirror:!control.mirror})}/>{t('motion.mirror')}</label>
          {button(t('mesh.remove'),()=>{save({...sheet,controls:controls.filter((_,i)=>i!==row)});setRow(0);})}
          {button(tr('bake'),()=>void run(async()=>{const result=solveControls(rig,sheet);append(result.sheet);setResidual(result.residual);}))}
          {residual!==undefined&&<small>IK Δ {residual.toPrecision(3)}</small>}
        </>)}
      </>}
      {tab==='cues'&&<CueStudio {...props} update={save} frame={frame} onError={()=>setError(true)}/>}
      {tab==='verify'&&<>
        {button(tr('verify'),()=>void run(async()=>{
          setReport(undefined);
          const bytes=await encodedMotion(paths,model,rig,change);
          const reopened=await loadRig(paths,model,rig.clip.id,bytes);
          setReport({...comparePoses(rig,sheet,reopened),rig:reopened,layers:sheet.layers,timing:sheet.timing});
        }))}
        {report&&<><div className="km-errors">{report.errors.slice(0,512).map((_,i)=>{
          const step=report.errors.length/Math.min(512,report.errors.length);
          const peak=Math.max(...report.errors.slice(Math.floor(i*step),Math.floor((i+1)*step)));
          return <i key={i} style={{height:Math.max(2,32*peak/(report.worst.score||1))}}/>;
        })}</div>
        {button(rig.bones[report.worst.bone].name+' · '+report.worst.frame+' · Δ '+report.worst.angle.toPrecision(3)+'° / '+report.worst.distance.toPrecision(3),()=>{
          props.onOptions({...props.options,bone:report.worst.bone});void viewer.playback('seek',report.worst.frame/(sheet.timing??rig.clip).rate);
        })}
        <button type="button" aria-pressed={studio.comparison?.rig===report.rig&&studio.mode==='pose'} onClick={()=>{
          const active=studio.comparison?.rig===report.rig&&studio.mode==='pose';
          studio.setComparison(active?undefined:{rig:report.rig,layers:sheet.layers});
          if(!active){studio.setMode('pose');studio.setOriginal(false);}
        }}>{tr('overlay')}</button></>}
      </>}
      {error&&<small role="alert">{t('motion.error')}</small>}
    </fieldset>
  </details>;
}
