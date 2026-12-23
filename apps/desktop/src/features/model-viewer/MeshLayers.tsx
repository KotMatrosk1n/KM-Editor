/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { useEffect, useRef, useState } from 'react';
import { useLocalization } from '../../localization';
import { download } from './motionBridge';
import { type Painting, readLayer } from './meshPaint';

type Picker = (options: { types: { accept: Record<string,string[]> }[] }) => Promise<FileSystemFileHandle[]>;
export function MeshLayers({ paint, refresh }: { paint: Painting; refresh: () => void }) {
  const { t } = useLocalization();
  const tr = (key:string) => t('mesh.' + key);
  const [watch,link] = useState<{handle:FileSystemFileHandle; layer:number}>();
  const [error,fail] = useState(false);
  const [busy,working] = useState(false);
  const latest = useRef(refresh);
  latest.current = refresh;
  const picker = (window as Window & { showOpenFilePicker?: Picker }).showOpenFilePicker;
  const { width, height } = paint.image;
  const stem = paint.texture.id.split('/').at(-1);
  useEffect(() => {
    link(undefined); fail(false);
  }, [paint]);
  useEffect(() => {
    if (!watch) return;
    let live=true, reading=false, last=-1;
    const reload = async () => {
      if (!live || reading || paint.last) return;
      reading=true;
      try {
        const f = await watch.handle.getFile();
        if (!live || last===f.lastModified) return;
        const layer = await readLayer(f,width,height);
        if (!live || paint.last) return;
        const active = paint.index;
        paint.index=watch.layer;
        paint.record(); paint.layers[watch.layer]=layer; paint.index=active;
        paint.render(); last=f.lastModified; latest.current(); fail(false);
      } catch { if(live) fail(true); }
      finally { reading=false; }
    };
    void reload();
    const timer=window.setInterval(()=>void reload(),1500);
    return () => { live=false; window.clearInterval(timer); };
  },[paint,watch,width,height]);
  const open = async (file:File) => {
    working(true); fail(false);
    try {
      if(file.size>96000000) throw Error();
      const value = JSON.parse(await file.text());
      if (value.version!==1 || value.width!==width || value.height!==height || !Array.isArray(value.layers)
        || !value.layers.length || value.layers.length>8 || width*height*value.layers.length>32000000) throw Error();
      const layers = [];
      for(const item of value.layers) {
        if(typeof item!=='string'||!item.startsWith('data:image/png;base64,')) throw Error();
        const bytes = Uint8Array.from(atob(item.slice(22)),c=>c.charCodeAt(0));
        layers.push(await readLayer(new File([bytes],'layer.png',{type:'image/png'}),width,height));
      }
      paint.history=[]; paint.future=[]; paint.index=layers.length-1; paint.layers=layers;
      paint.render(); latest.current();
    } catch { fail(true); } finally { working(false); }
  };
  return <details><summary>{tr('preset')}</summary>
    <div className="mesh-row">
      <button type="button" disabled={busy} onClick={()=>{
        download(stem+'.kpaint',new Blob([JSON.stringify({version:1,width,height,layers:paint.layers.map(c=>c.toDataURL())})]));
      }}>{tr('save')}</button>
      <label className="mesh-input">{tr('load')}
        <input type="file" accept=".kpaint" disabled={busy||!!watch||paint.history.length>0} onChange={e=>{
          const f=e.target.files?.[0];e.target.value='';if(f)void open(f);
        }}/>
      </label>
      {picker && <button type="button" disabled={busy || (!watch && (paint.layers.length>=8 || width*height*(paint.layers.length+1)>32000000))}
        aria-pressed={!!watch} onClick={async()=>{
          if(watch){link(undefined);return;}
          try {
            const [handle]=await picker.call(window,{types:[{accept:{'image/png':['.png'],'application/octet-stream':['.dds']}}]});
            const layer=document.createElement('canvas');layer.width=width;layer.height=height;
            link({handle,layer:paint.layers.push(layer)-1});
          } catch(e) { if((e as Error).name!=='AbortError') fail(true); }
        }}>{watch?watch.handle.name+' ×':tr('sync')}</button>}
    </div>
    <p>{tr('presetHelp')}</p>
    {error && <PublishedInlineEditorError domain="workflow.modelViewer" message={tr('error')} />}
  </details>;
}
