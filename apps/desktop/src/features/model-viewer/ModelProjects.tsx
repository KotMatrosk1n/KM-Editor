/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useEffect, useRef, useState } from 'react';
import { FolderOpen } from 'lucide-react';
import { useLocalization } from '../../localization';
import { type ModelEditHistory } from './ModelEditHistory';

type Version={id:string;name:string;date:number;source:string;data:Record<string,unknown>};
type Entry=Omit<Version,'source'|'data'>;
export async function storage<T>(key:string,value?:T):Promise<T|undefined>{
  const db=await new Promise<IDBDatabase>((resolve,reject)=>{
    const open=indexedDB.open('km-model-projects',1);
    open.onupgradeneeded=()=>open.result.createObjectStore('workspace');
    open.onerror=()=>reject(open.error);
    open.onsuccess=()=>resolve(open.result);
  });
  try{
    return await new Promise<T|undefined>((resolve,reject)=>{
      const tx=db.transaction('workspace',value===undefined?'readonly':'readwrite');
      const records=tx.objectStore('workspace');
      const op=value===undefined?records.get(key):value===null?records.delete(key):records.put(value,key);
      tx.onabort=()=>reject(tx.error);
      tx.oncomplete=()=>resolve(value===undefined?op.result:value);
    });
  }finally{db.close();}
}
export function ModelProjects({history,scope,source,disabled,dirty}:{
  history:ModelEditHistory;scope:string;source:string;disabled:boolean;dirty:boolean;
}){
  const {t}=useLocalization();
  const [list,setList]=useState<Entry[]>([]),[name,setName]=useState(''),[error,setError]=useState(false);
  const [search,setSearch]=useState(''),[commands,setCommands]=useState<HTMLButtonElement[]>([]);
  const panel=useRef<HTMLDetailsElement>(null),input=useRef<HTMLInputElement>(null);
  const latest=useRef({source,disabled,dirty});
  latest.current={source,disabled,dirty};
  const [removing,setRemoving]=useState('');
  const timer=useRef<number|undefined>(undefined);
  const queue=useRef(Promise.resolve());
  function save(name:string){
    if(!latest.current.source||latest.current.disabled||history.locked||(!name&&!latest.current.dirty))return;
    const id=name?crypto.randomUUID():'auto',date=Date.now();
    const snapshot={id,name,date,source:latest.current.source,data:history.capture()};
    queue.current=queue.current.then(async()=>{
      const before=await storage<Entry[]>(scope)??[];
      const next=[{id,name,date},...before.filter(e=>e.id!==id)];
      await storage(scope+id,snapshot);
      await storage(scope,next);
      setList(next);setError(false);
    }).catch(()=>setError(true));
  }
  useEffect(()=>{
    let live=true;
    storage<Entry[]>(scope).then(v=>{if(live)setList(v??[]);}).catch(()=>setError(true));

    history.changed=()=>{
      clearTimeout(timer.current);
      timer.current=window.setTimeout(()=>save(''),1600);
    };
    function shortcuts(e:KeyboardEvent){
      if(e.key!=='F3'||!panel.current)return;
      e.preventDefault();panel.current.open=true;find('');input.current?.focus();
    }
    window.addEventListener('keydown',shortcuts);
    return ()=>{live=false;history.changed=()=>{};clearTimeout(timer.current);window.removeEventListener('keydown',shortcuts);};
  },[scope,history]);
  function find(text:string){
    setSearch(text);
    const root=panel.current?.closest('.model-viewer');
    const matches=Array.from(root?.querySelectorAll('button')??[]).filter(b=>!panel.current?.contains(b)
      && !b.matches(':disabled') && b.getClientRects().length && (b.title||b.textContent)?.toLowerCase().includes(text.toLowerCase()));
    setCommands(matches.slice(0,12));
  }
  function forget(id:string){
    if(removing!==id){setRemoving(id);return;}
    queue.current=queue.current.then(async()=>{
      const next=(await storage<Entry[]>(scope)??[]).filter(e=>e.id!==id);
      await storage(scope,next);
      await storage(scope+id,null);
      setList(next);setRemoving('');setError(false);
    }).catch(()=>setError(true));
  }
  async function open(id:string){
    try{
      await queue.current;
      const version=await storage<Version>(scope+id);
      if(!panel.current||history.locked)return;
      if(!version || version.source!==latest.current.source || latest.current.disabled)throw Error();
      clearTimeout(timer.current);
      history.restore(version.data);setName(version.name);setError(false);
      panel.current!.open=false;
    }catch{setError(true);}
  }
  return <details className="mesh-projects" ref={panel}>
    <summary title={t('mesh.projects')} aria-label={t('mesh.projects')}><FolderOpen size={16}/></summary>
    <div>
      <input ref={input} type="search" placeholder={t('mesh.commands')+' (F3)'} value={search}
        onChange={e=>find(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'&&search.trim()&&commands[0]){panel.current!.open=false;commands[0].click();}}}/>
      {commands.map((c,i)=><button key={i} type="button" onClick={()=>{panel.current!.open=false;c.click();}}>{c.title||c.textContent}</button>)}
      <h4>{t('mesh.projects')}</h4>
      <div className="mesh-row"><input value={name} maxLength={80} placeholder={t('mesh.saveAs')} onChange={e=>setName(e.target.value)}/>
        <button type="button" disabled={!name.trim()||disabled||!source} onClick={()=>save(name.trim())}>{t('mesh.saveAs')}</button></div>
      {error&&<PublishedInlineEditorError domain="workflow.modelViewer" message={t('mesh.error')} />}
      {list.map(e=><div className="mesh-row" key={e.id}><button disabled={disabled||!source} type="button" onClick={()=>void open(e.id)}>
        {e.name||t('mesh.recover')} · {new Date(e.date).toLocaleString()}</button>
        <button type="button" disabled={disabled} onClick={()=>forget(e.id)}
          onBlur={()=>setRemoving('')} title={t('mesh.forget')}>{removing===e.id?t('mesh.forget'):'×'}</button></div>)}
    </div>
  </details>;
}

export function Presets<T>({kind,label,read,apply,disabled=false,canSave=true}:{
  kind:string;label:string;read:()=>T;apply:(value:T)=>void;disabled?:boolean;canSave?:boolean;
}){
  const {t}=useLocalization();
  const scope='library/'+kind+'/';
  const [items,setItems]=useState<Entry[]>([]),[id,setId]=useState(''),[name,setName]=useState('');
  const [busy,setBusy]=useState(false),[failed,setFailed]=useState(false);
  const pending=busy||disabled;
  async function run(action:()=>Promise<void>){
    if(pending)return;
    setBusy(true);setFailed(false);
    try{await action();}catch{setFailed(true);}finally{setBusy(false);}
  }
  async function load(){
    const all=await storage<Entry[]>(scope)??[];
    setItems(all);setId(all[0]?.id??'');
  }
  async function save(){
    const entry={id:crypto.randomUUID(),date:Date.now(),name:name.trim()};
    const value=read();
    const next=[entry,...(await storage<Entry[]>(scope)??[])];
    await storage(scope+entry.id,value);
    await storage(scope,next);
    setItems(next);setId(entry.id);setName('');
  }
  async function remove(){
    const next=(await storage<Entry[]>(scope)??[]).filter(e=>e.id!==id);
    await storage(scope,next);
    await storage(scope+id,null);
    setItems(next);setId(next[0]?.id??'');
  }
  return <details className="mesh-presets" onToggle={e=>{if(e.currentTarget.open)void run(load);}}>
    <summary>{label}</summary>
    <div><input aria-label={t('mesh.saveAs')} maxLength={64} placeholder={t('mesh.saveAs')} value={name} onChange={e=>setName(e.target.value)}/>
      <button type="button" disabled={pending||!name.trim()||!canSave} onClick={()=>void run(save)}>{t('mesh.saveAs')}</button></div>
    {!!items.length&&<><CatalogOptionInput site="model-project" label={label}
      value={id}
      options={items.map(e => ({ value: e.id, label: e.name }))}
      onChange={setId} />
      <div><button type="button" disabled={pending||!id} onClick={()=>void run(async()=>{
        const value=await storage<T>(scope+id);
        if(value===undefined)throw Error();
        apply(value);
      })}>{t('mesh.apply')}</button>
      <button type="button" disabled={pending||!id} onClick={()=>void run(remove)}>{t('mesh.forget')}</button></div></>}
    {failed&&<PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('mesh.error')} />}
  </details>;
}
