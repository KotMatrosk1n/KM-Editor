/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useRef, useState } from 'react';
import { Eye, EyeOff, Scan, ScanEye } from 'lucide-react';
import { useLocalization } from '../../localization';
import type { ModelProperties, ModelTexture, TextureChange, AssetChange } from './modelTextureBridge';
import type { useModelViewport, ModelViewOptions } from './useModelViewport';

export type TreeRow = {
  key: string; name:string; detail?:string; selected?:boolean; dirty?:boolean;
  select:()=>void; disabled?:boolean; visible?:boolean; toggle?:()=>void; depth?:number;
};
export function TreeGroup({title,rows,search,open=false}:{
  title:string;rows: TreeRow[];search:string;open?:boolean;
}) {
  const [expanded,expand]=useState(open);
  const list=useRef<HTMLDivElement>(null);
  const selected=rows.find(r=>r.selected)?.key;
  useEffect(()=>{
    const row=list.current?.querySelector<HTMLElement>('[aria-pressed="true"]');
    if(row && list.current) list.current.scrollTop=row.offsetTop-list.current.clientHeight/2;
  },[selected,expanded]);
  const {t}=useLocalization();
  const matches=search?rows.filter(r=>(r.name+' '+(r.detail??'')).toLowerCase().includes(search.toLowerCase())):rows;
  if(!matches.length)return null;
  return <section className="tree-group">
    <button type="button" aria-expanded={!!search||expanded} disabled={!!search} onClick={()=>expand(!expanded)}>
      {search||expanded?'▾':'▸'} {title} · {matches.length}{matches.some(r=>r.dirty)?' *':''}
    </button>
    {(search||expanded)&&<div ref={list}>{matches.map(row=><div className="tree-item" key={row.key}>
      {row.toggle && <button type="button" onClick={row.toggle} aria-label={t('modelWorkspace.partVisible',{name:row.name})}
        role="checkbox" aria-checked={row.visible}>{row.visible?<Eye size={14}/>:<EyeOff size={14}/>}</button>}
      <button type="button" aria-pressed={!!row.selected} data-localization-ignore="true"
        title={row.name} disabled={row.disabled} onClick={row.select}>
        <span style={{paddingInlineStart: Math.min(6,row.depth??0)*.65+'rem'}}>
          {row.dirty?'* ':''}{row.name}{row.detail&&<small>{row.detail}</small>}
        </span>
      </button>
    </div>)}</div>}
  </section>;
}

export function ModelTree({viewer,options,setOptions,selectPart,properties,textures,current,assets,changes,onMaterial,onTexture,onBone,onClip}:{
  viewer: ReturnType<typeof useModelViewport>;options: ModelViewOptions; setOptions:(v:ModelViewOptions)=>void;
  selectPart:(id:number)=>void; properties:ModelProperties|null; textures:ModelTexture[]; current:string;
  assets:AssetChange[];changes:TextureChange[];onMaterial:(id:string,name:string)=>void;onTexture:(id:string)=>void;
  onBone:(index:number)=>void;onClip:(id:string)=>void;
}) {
  const {t}=useLocalization();
  const [search,setSearch]=useState('');
  const info=viewer.info;
  if(!info)return null;
  const {parts,bones,clips}=info;
  const active=parts.find(p=>p.id===options.selected);
  const materials=properties?.materials.flatMap(asset=>{
    const edits=new Set(assets.find(a=>a.asset===asset.id)?.changes.map(c=>c.key));
    const changed=new Set(asset.fields.filter(f=>edits.has(f.key)).map(f=>f.material));
    return [...new Set(asset.fields.map(f=>f.material))].map(name=>{
      const key=asset.id+'|'+name;
      return {key,name,selected:active?.material===name,dirty:changed.has(name),select:()=>onMaterial(key,name)};
    });
  })??[];
  const isolate=t('modelWorkspace.isolate'), all=t('modelWorkspace.showAll');
  return <>
    <div className="desk-filter">
      <input type="search" value={search} onChange={e=>setSearch(e.target.value)} aria-label={t('desk.search')} placeholder={t('desk.search')}/>
      <button type="button" title={isolate} aria-label={isolate} disabled={!active}
        onClick={()=>setOptions({...options,hidden:parts.filter(p=>p!==active).map(p=>p.id)})}><Scan size={15}/></button>
      <button type="button" title={all} aria-label={all} disabled={!options.hidden.length}
        onClick={()=>setOptions({...options,hidden:[]})}><ScanEye size={15}/></button>
    </div>
    <TreeGroup open search={search} title={t('modelWorkspace.parts')} rows={parts.map(p=>{
      const visible=!options.hidden.includes(p.id);
      return {key:String(p.id),name:p.name,detail:p.material,selected:p===active,visible,
        dirty:materials.some(m=>m.dirty&&m.name===p.material),
        select:()=>selectPart(p.id),toggle:()=>setOptions({...options,hidden:visible?[...options.hidden,p.id]:options.hidden.filter(n=>n!==p.id)})};
    })}/>
    <TreeGroup search={search} title={t('modelWorkspace.materials')} rows={materials}/>
    <TreeGroup search={search} title={t('modelWorkspace.textures')} rows={textures.map(texture=>({
      key:texture.id,name:texture.id.split('/').at(-1)!,detail:texture.materials.join(', '),selected:current===texture.id,
      dirty:changes.some(c=>c.texture===texture.id),select:()=>onTexture(texture.id)
    }))}/>
    <TreeGroup search={search} title={t('mesh.rigging')} rows={bones.map((b,i)=>{
      let depth=0,parent=b.parent;
      while(bones[parent]&&parent!==i&&depth<6){depth++;parent=bones[parent].parent;}
      return {key:String(i),name:b.name,depth,selected:options.skeleton&&options.bone===i,select:()=>onBone(i)};
    })}/>
    <TreeGroup search={search} title={t('mesh.animation')} rows={clips.map(name=>({
      key:name,name,selected:info.clip===name,select:()=>onClip(name)
    }))}/>
  </>;
}
