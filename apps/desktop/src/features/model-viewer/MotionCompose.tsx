/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useState } from 'react';
import { useLocalization } from '../../localization';
import { compose, smoothTurns, type Segment } from './motionTools';
import { bake, editableBone, type Layer, type Sheet, type Rig } from './motion';
import { ModelFrameInput } from './ModelWorkspaceTools';

export function MotionCompose({rig,sheet,update,bone,frame,clip,copy}:{
  rig:Rig; sheet:Sheet; update:(s:Sheet)=>void; bone:number; frame:number; clip?:Segment; copy:(c:Segment)=>void;
}) {
  const {t}=useLocalization();
  const [end,setEnd]=useState(rig.clip.frames-1), [fade,setFade]=useState(3);
  const [ease,setEase]=useState(100),[region,setRegion]=useState(-1);
  const [error,setError]=useState(false);
  function add(create:()=>Layer) {
    try {
      const layer=create();
      if (!layer.keys.some(k=>k.value.some(v=>Math.abs(v)>1e-6)) || sheet.layers.length>=64) throw Error();
      const next={...sheet,layers:[...sheet.layers,layer]};
      bake(rig,next);
      setError(false);update(next);
    } catch { setError(true); }
  }
  return <details><summary>{t('tools.compose')}</summary>
    <small>{t('tools.composeHelp')}</small>
    <div className="motion-controls">
      <ModelFrameInput label={t('modelWorkspace.rangeEnd')} min={frame} max={rig.clip.frames-1} value={Math.max(frame,end)} onCommit={setEnd}/>
      <button type="button" onClick={()=>copy({rig,sheet,first:frame,last:Math.max(frame,end)})}>{t('tools.copy')}</button>
    </div>
    {clip && <>
      <small data-localization-ignore="true">{clip.rig.clip.id} · {clip.first} / {clip.last}</small>
      <CatalogOptionInput site="motion-compose-region" label={t('tools.region')}
        value={region}
        options={[{ value: -1, label: t('tools.all') }, ...rig.bones.flatMap((b, value) =>
          editableBone(rig, value) ? [{ value, label: b.name }] : [])]}
        onChange={choiceValue => setRegion(+choiceValue)} />
      <div className="motion-controls">
        <ModelFrameInput label={t('tools.fade')} min={0} max={rig.clip.frames} value={Math.min(rig.clip.frames,fade)} onCommit={setFade}/>
        <label>{t('tools.ease')} <input type="range" value={ease} onChange={e=>setEase(+e.target.value)}/></label>
        <button type="button" onClick={()=>add(()=>compose(clip,rig,sheet,frame,region,fade,ease/100))}>{t('tools.paste')}</button>
      </div>
    </>}
    <button type="button" disabled={!rig.bones[bone]||!editableBone(rig,bone)} onClick={()=>add(()=>smoothTurns(rig,sheet,bone,t('tools.smooth')))}>{t('tools.smooth')} · {rig.bones[bone]?.name}</button>
    {error&&<PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('tools.noChange')} />}
  </details>;
}
