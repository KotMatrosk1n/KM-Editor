/* SPDX-License-Identifier: GPL-3.0-only */
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useState } from 'react';
import { useLocalization } from '../../localization';
import type { ProjectPaths } from '../../bridge/contracts';
import { loadModelProperties, type AssetChange, type ModelProperties, type ModelResource } from './modelTextureBridge';
import { buildChanges, leaf, readOps, retarget, type Operation, type Request } from './resourceEdits';

type Props = {
  tab:string; paths:ProjectPaths; model:string; properties:ModelProperties; staged:AssetChange[]; disabled:boolean;
  catalog:{ id:string; name:string; formLabel?:string|null; shiny:boolean }[];
  onStage:(model:string,changes:AssetChange[])=>Promise<boolean>;
};
type Kind = Operation['kind'];
const titles = { joint:'mesh.newJoint', action:'mesh.newAction', event:'mesh.nativeEvents', shader:'mesh.newProgram' };

export function ModelResources(props:Props) {
  const files = props.properties.structures ?? [];
  const kinds:Kind[] = props.tab === 'parts' ? ['joint'] : props.tab === 'animation' ? ['action','event'] :
    props.tab === 'materials' ? ['shader'] : [];
  return <>{kinds.map(kind=>{
    const rows = files.filter(f=>({ joint:f.bones.length, action:f.actions.length, shader:f.programs.length, event:f.events.length })[kind]);
    if (kind === 'joint') rows.sort((a,b) => b.bones.length - a.bones.length);
    return rows.length ? <ResourcePanel key={kind} {...props} kind={kind} rows={rows} /> : null;
  })}</>;
}

function ResourcePanel(props:Props & { kind:Kind; rows:ModelResource[] }) {
  const { t } = useLocalization();
  const { kind, rows, properties, staged, model, catalog, paths, disabled, onStage } = props;
  const [fileIndex,setFile] = useState(0);
  const [index,setIndex] = useState(0);
  const [name,setName] = useState('');
  const [independent,setIndependent] = useState(false);
  const [trigger,setTrigger] = useState(-1);
  const [offset,setOffset] = useState([0,0,0]);
  const [copyRequested,setCopy] = useState(false);
  const [all,setAll] = useState(false);
  const [dest,setDest] = useState('');
  const [switches,setSwitches] = useState<Record<string,boolean>>({});
  const [params,setParams] = useState<Record<string,string>>({});
  const [range,setRange] = useState<number[]>([]);
  const [filter,setFilter] = useState('');
  const [targets,setTargets] = useState<string[]>([]);
  const [status,setStatus] = useState('');
  const [busy,setBusy] = useState(false);

  const file = rows[fileIndex] ?? rows[0];
  const prior = readOps(staged.find(a=>a.asset===file.id)).filter(op=>op.kind===kind);
  const bones = [...file.bones,...prior.map(op=>op.name!)];
  const names = kind === 'joint' ? bones : kind === 'action' ? file.actions : kind === 'shader' ?
    file.programs.map(p=>p.material+' / '+p.shader) : file.events.map(e=>[e.name,e.detail,e.start].filter(v=>v!=='').join(' / '));
  const selected = index < names.length + (kind === 'joint' ? 1 : 0) ? index : 0;
  const program = file.programs[selected];
  const cloneOnly = kind === 'shader' && !Object.keys(program.switches).length;
  const copy = copyRequested || cloneOnly;
  const cue = file.events[selected];
  const saved = !copy && kind==='event' ? prior.find(op=>op.target===selected) : undefined;
  const parameters = {...saved?.parameters,...params};
  const fields = (cue?.parameters ?? []).filter(p=>cue.parameters?.filter(x=>x.key===p.key).length===1);
  const current = prior.find(op=>!op.name && op.index===selected)?.switches;
  const values = {...program?.switches,...current,...switches};
  const destination = (copy && properties.structures?.find(f=>f.id===dest)) || file;
  const start = range[0] ?? saved?.start ?? cue?.start ?? 0;
  const end = range[1] ?? saved?.end ?? cue?.end ?? 0;
  const clipHash = file.clipHashes?.[selected];
  const route = kind === 'action' && trigger >= 0 && trigger !== selected;
  const moving = route && /walk|run|dash|stepin|stepout|jump/i.test(file.actions[selected]) && /idle|wait/i.test(file.actions[trigger]);
  const needsName = kind === 'joint' || kind === 'action' || (kind === 'shader' && copy);
  const taken = [...(kind==='shader'?file.programs.map(p=>p.material):names), ...prior.map(x=>x.name??'')];
  const duplicate = taken.some(s=>s.toLowerCase()===name.toLowerCase());
  const validName = !needsName || (!duplicate && /^[a-zA-Z0-9_]{1,64}$/.test(name) && (!route || name.length<=55));
  const validParameters = !fields.some(p=>p.key==='Probability' && p.kind===1 &&
    !/^(?:100|[1-9]?[0-9])$/.test(parameters[p.key] ?? p.value));
  const allowed = (kind!=='event' || validParameters) && validName && !moving && (kind !== 'event' || Number.isInteger(start) && Number.isInteger(end) &&
    start>=0 && start<end && end<=destination.frames) && (kind !== 'shader' || copy || Object.keys(switches).length>0) &&
    (kind !== 'joint' || offset.every(v=>Number.isFinite(v) && Math.abs(v)<=10000));
  function reset(i:number) {
    setIndex(i); setParams({}); setIndependent(false); setTrigger(-1); setRange([]); setDest(''); setSwitches({}); setStatus('');
  }
  function requests():Request[] {
    const index = selected;
    if (kind==='joint') return [{file,op:{kind,index:index===bones.length?-1:index,name,offset}}];
    if (kind==='action') return [{file,op:{kind,index,name,clipHash:independent && clipHash || undefined,target:route?trigger:undefined}}];
    if (kind==='event') return [{file:destination,op:{kind,index,start,end,parameters:Object.keys(parameters).length?parameters:undefined,target:copy?undefined:index,
      template:destination!==file?file.id:undefined,templateHash:destination!==file?properties.assets.find(a=>a.id===file.id)?.sourceHash:undefined}}];
    if (all && !copy) return file.programs.flatMap((p,i)=>p.shader===program.shader &&
      Object.keys(switches).every(k=>Object.hasOwn(p.switches,k)) ? [{file,op:{kind,index:i,switches}}] : []);
    return [{file,op:{kind,index,name:copy?name:undefined,switches:copy?values:switches}}];
  }
  async function stage() {
    if (disabled || busy || !allowed) return;
    setBusy(true);
    let label = '';
    try {
      const changes = buildChanges(properties,staged,requests());
      for (const [i,id] of targets.entries()) {
        label = catalog.find(x=>x.id===id)?.name ?? id;
        setStatus(label+' '+(i+1)+' / '+targets.length);
        const other = await loadModelProperties(paths,id);
        const extra = buildChanges(other,[],retarget(properties,other,requests()),id);
        if (extra.some(e=>changes.some(c=>c.asset===e.asset))) throw Error('shared');
        changes.push(...extra);
      }
      label = '';
      if (!await onStage(model,changes)) throw Error('stage');
      setStatus(t('mesh.staged')+' · '+changes.length);
      setName(''); setSwitches({}); setTargets([]);
    } catch {
      setStatus([label,t('mesh.matchFailed')].filter(Boolean).join(' · '));
    } finally { setBusy(false); }
  }
  const matches = catalog.filter(x=>x.id!==model &&
    (x.name+' '+x.id).toLowerCase().includes(filter.trim().toLowerCase()));
  const title = t(titles[kind]);
  const choose = (value:number, items:string[], update:(i:number)=>void, label:string) =>
    <CatalogOptionInput site="model-resource" label={label}
      value={value}
      options={items.map((label, value) => ({ value, label }))}
      onChange={choiceValue => update(Number(choiceValue))} />;
  return <details className="model-pose model-resources">
    <summary>{title}{prior.length>0 && ' ('+prior.length+')'}</summary>
    <fieldset disabled={disabled || busy} onChange={()=>setStatus('')}>
      {rows.length>1 && choose(fileIndex,rows.map(f=>leaf(f.id)),i=>{setFile(i);reset(0);},t('mesh.file'))}
      {kind==='joint' && <small>{t('mesh.parent')}</small>}
      {kind==='joint' ? choose(selected,[...names,t('mesh.newRoot')],reset,t('mesh.parent')) :
        choose(selected,names,reset,title)}
      {kind==='action' && <>
        <label className="model-compact-row">
          <input type="checkbox" disabled={!clipHash} checked={independent && !!clipHash}
            onChange={e=>setIndependent(e.target.checked)} />{t('mesh.ownFiles')}
        </label>
        <label>{t('mesh.route')}
          {choose(trigger+1,[t('mesh.noRoute'),...file.actions],i=>setTrigger(i-1),t('mesh.route'))}
        </label>
        <small>{moving?t('mesh.stationary'):independent && clipHash?t('mesh.copyHelp'):t('mesh.routeHelp',{name:name||'…'})}</small>
      </>}
      {(kind==='event' || kind==='shader' && !cloneOnly) && <label className="model-compact-row">
        <input type="checkbox" checked={copy} onChange={e=>setCopy(e.target.checked)} />{t('mesh.createCopy')}
      </label>}
      {needsName && <>
        <input aria-label={t('mesh.name')} placeholder={t('mesh.name')} value={name}
          maxLength={route?55:64} onChange={e=>setName(e.target.value)} />
        {name && !validName && <small>{t(duplicate?'modelWorkspace.duplicateName':'mesh.nameRule')}</small>}
      </>}
      {kind==='joint' && <>
        <small>{t('mesh.localOffset')}</small>
        <div className="model-compact-row">{offset.map((v,i)=><label key={i} className="model-flex">{'XYZ'[i]}
          <input type="number" step="any" value={Number.isFinite(v)?v:''} onChange={e=>{
            const next = [...offset]; next[i]=e.target.valueAsNumber; setOffset(next);
          }} /></label>)}</div>
      </>}
      {kind==='shader' && <>
        <small>{t(cloneOnly?'mesh.programCopyOnly':'mesh.switchHelp')}</small>
        <div className="model-resource-list">
          {Object.entries(values).map(([key,value])=><label className="model-compact-row" key={key} data-localization-ignore="true">
            <input type="checkbox" checked={value} onChange={e=>setSwitches({...switches,[key]:e.target.checked})} />{key}
          </label>)}
        </div>
        {!copy && <label className="model-compact-row">
          <input type="checkbox" checked={all} onChange={e=>setAll(e.target.checked)} />{t('mesh.compatible')}
        </label>}
      </>}
      {kind==='event' && <>
        <small>{t('mesh.eventHelp')}</small>
        {fields.length>0 && <details>
          <summary>{t('mesh.eventSettings')}</summary>
          {fields.map(p=>{
            const value = parameters[p.key] ?? p.value;
            const update = (v:string) => setParams(prev=>({...prev,[p.key]:v}));
            const options = [...new Set(rows.flatMap(f=>f.events.filter(e=>e.name===cue.name)
              .flatMap(e=>e.parameters?.filter(x=>x.key===p.key && x.kind===p.kind).map(x=>x.value) ?? [])))];
            return <label className="model-compact-row" key={p.key}>
              <span data-localization-ignore="true">{p.key}</span>
              {p.kind===3 ? <input type="checkbox" checked={value==='1'} onChange={e=>update(e.target.checked?'1':'0')} /> :
                p.kind===1 && p.key==='Probability' ?
                  <input type="number" min={0} max={100} step={1} value={value} onChange={e=>update(e.target.value)} /> :
                  options.length>1 ? choose(options.indexOf(value),options,i=>update(options[i]),p.key) :
                  <small data-localization-ignore="true">{value}</small>}
            </label>;
          })}
          <small>{t('mesh.cueTiming')}</small>
        </details>}
        {copy && <CatalogOptionInput site="model-resource-destination" label={t('mesh.destination')} showLabel
          value={destination.id}
          options={properties.structures?.filter(f => f.frames > 0).map(f => ({ value: f.id, label: leaf(f.id) })) ?? []}
          onChange={setDest} />}
        <div className="model-compact-row">{[start,end].map((v,i)=><label className="model-flex" key={i}>
          {t(i?'modelWorkspace.rangeEnd':'modelWorkspace.rangeStart')}
          <input type="number" min={i?start+1:0} max={destination.frames-(i?0:1)} value={Number.isFinite(v)?v:''}
            onChange={e=>setRange(i?[start,e.target.valueAsNumber]:[e.target.valueAsNumber,end])} /></label>)}
          <small>/ {destination.frames}</small>
        </div>
      </>}
      {(kind==='joint' || kind==='shader' && copy) && <small>{t('mesh.afterApply')}</small>}
      {catalog.length>1 && <details>
        <summary>{t('mesh.moreModels')} ({targets.length})</summary>
        <input type="search" value={filter} onChange={e=>setFilter(e.target.value)} placeholder={t('modelViewer.search')} />
        <div className="model-resource-list">
          {matches.slice(0,100).map(x=><label className="model-compact-row" key={x.id} title={x.id}>
            <input type="checkbox" checked={targets.includes(x.id)} onChange={e=>setTargets(e.target.checked?
              [...targets,x.id]:targets.filter(id=>id!==x.id))} />
            <span data-localization-ignore="true">{x.name} {x.formLabel} {x.shiny?t('modelViewer.shiny'):''}</span>
          </label>)}
        </div>
      </details>}
      <button type="button" disabled={!allowed} onClick={()=>void stage()}>{t('mesh.stageResource')} ({requests().length})</button>
      {status && <small role="status">{status}</small>}
    </fieldset>
  </details>;
}
