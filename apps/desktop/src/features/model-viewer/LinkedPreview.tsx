/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { useState } from 'react';
import { useLocalization } from '../../localization';
import type { ProjectPaths } from '../../bridge/contracts';
import { loadTextureImage, type ModelTexture, type TextureChange } from './modelTextureBridge';
import { pixels } from './meshExchange';

export function changedPixels(a:string,b:string) {
  const from=atob(a),to=atob(b);
  if(from.length!==to.length||from.length%4)throw Error('size');
  let changed=0;
  for(let i=0;i<from.length;i+=4)
    if(from[i]!==to[i]||from[i+1]!==to[i+1]||from[i+2]!==to[i+2]||from[i+3]!==to[i+3])changed++;
  return changed;
}

export function LinkedPreview({paths,model,targets,textures,changes}:{
  paths:ProjectPaths;model:string;targets:string[];textures:ModelTexture[];changes:TextureChange[];
}) {
  const {t}=useLocalization();
  const [report,setReport]=useState<{changes:TextureChange[];rows:{id:string;count:number;url:string}[]}>();
  const [busy,setBusy]=useState(false),[failed,setFailed]=useState(false);
  async function compare(){
    setBusy(true);setFailed(false);
    try {
      const rows=[];
      for(const id of targets){
        const tex=textures.find(a=>a.id===id)!, rules=changes.find(c=>c.texture===id)?.changes??[];
        const before=await loadTextureImage(paths,model,tex,[]);
        const after=rules.length?await loadTextureImage(paths,model,tex,rules):before;
        const count=changedPixels(before.pixels,after.pixels);
        const thumb=pixels(136,68),ctx=thumb.getContext('2d')!;
        [before,after].forEach(({width,height,pixels:data},i)=>{
          const scale=Math.min(66/width,66/height);
          ctx.drawImage(pixels(width,height,data),i*68,0,width*scale,height*scale);
        });
        rows.push({id,count,url:thumb.toDataURL()});
      }
      setReport({changes,rows});
    }catch{setFailed(true);}finally{setBusy(false);}
  }
  return <>
    <button type="button" disabled={busy} onClick={()=>void compare()}>{t(busy?'modelViewer.loading':'tools.pixels')}</button>
    {failed&&<PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('mesh.error')} />}
    {report?.changes===changes&&report.rows.map(row=><div key={row.id}>
      <img alt={t('modelWorkspace.originalReference')} src={row.url}/>
      <small>{row.id.split('/').pop()} · {row.count.toLocaleString()} px</small>
    </div>)}
  </>;
}
