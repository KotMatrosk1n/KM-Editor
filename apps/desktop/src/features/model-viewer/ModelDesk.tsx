/* SPDX-License-Identifier: GPL-3.0-only */
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { createContext, useContext, useEffect, useRef, useState, type CSSProperties, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { Box, CheckCheck, Film, FolderTree, Focus, ListChecks, Maximize2, Minimize2, Paintbrush, PanelRight, Rows3, SendToBack, Workflow, Wrench } from 'lucide-react';
import { useLocalization } from '../../localization';
import { ModelToolButton } from './ModelToolButton';

const groups = {
  layout: ['layout'], modeling: ['modeling','sculpt'], shading: ['shading','uv','paint'],
  rigging: ['rigging','expressions'], animation: ['animation'], exchange: ['exchange'], validation: ['validation'],
};
type Group = keyof typeof groups;
const names = Object.keys(groups) as Group[];
const icons = [Box, Wrench, Paintbrush, Workflow, Film, SendToBack, CheckCheck];
export const meshModes = Object.values(groups).flat().filter(name => !['layout','shading','animation'].includes(name));
export function groupOf(mode: string): Group {
  return names.find(name => groups[name].includes(mode)) ?? 'layout';
}
type Docks = {
  right?: number | null; left?: number; bottom?: number; panel?: 'tree' | 'changes' | '';
  inspector?: boolean; expanded?: boolean;
};
type Settings = { rooms?: Partial<Record<Group,Docks>>; comfortable?: boolean; frame?: boolean };
const storage = 'km-editor.model-viewer.docks.v1';
function readSettings(): Settings {
  try {
    const value = JSON.parse(localStorage.getItem(storage) ?? '{}');
    return value && typeof value === 'object' ? value : {};
  } catch { return {}; }
}
export function useModelDesk(mode: string, editing: boolean) {
  const group = groupOf(mode);
  const [settings, save] = useState(readSettings);
  const [focus, maximize] = useState(false);
  const docks = settings.rooms?.[group] ?? {};
  const update = (delta: Docks, room = group) => save(old => ({...old, rooms: {
    ...old.rooms, [room]: {...old.rooms?.[room], ...delta},
  }}));
  useEffect(() => {
    const timer = setTimeout(() => {
      try { localStorage.setItem(storage, JSON.stringify(settings)); } catch { /* Keep the session layout. */ }
    }, 150);
    return () => clearTimeout(timer);
  }, [settings]);
  useEffect(() => {
    if (!editing) { maximize(false); return; }
    const key = (e: KeyboardEvent) => {
      if (e.code !== 'Space' || !e.ctrlKey || e.altKey || e.metaKey || e.repeat || e.isComposing ||
        (e.target as HTMLElement)?.closest?.('input,textarea,select,[contenteditable=true],.modal-backdrop')) return;
      e.preventDefault();
      maximize(old => !old);
    };
    window.addEventListener('keydown',key,true);
    return () => window.removeEventListener('keydown',key,true);
  },[editing]);
  const style = {
    '--inspector-width': docks.right ? docks.right + 'px' : undefined,
    '--tree-width': docks.left ? docks.left + 'px' : undefined,
    '--tracks-height': docks.bottom ? docks.bottom + 'px' : undefined,
  } as CSSProperties;
  return { settings, save, group, mode, docks, update, focus, maximize, style,
    inspector: !focus && docks.inspector !== false, panel: focus ? '' : docks.panel };
}
export type Desk = ReturnType<typeof useModelDesk>;

export function WorkspaceBar({ desk, disabled, go, dirty }: {
  desk: Desk; disabled: boolean; go: (next: string) => void; dirty: boolean;
}) {
  const { t } = useLocalization();
  const { group, mode, settings, save, focus, maximize, update } = desk;
  const label = t(focus ? 'desk.restore' : 'desk.maximize');
  return <nav className="desk-bar" aria-label={t('mesh.workspace')}>
    {!focus && <>
      <ModelToolButton icon={FolderTree} label={t('desk.tree')} aria-pressed={desk.panel==='tree'}
        onClick={()=>update({panel:desk.panel==='tree'?'':'tree'})}/>
      <CatalogOptionInput site="model-workspace" label={t('mesh.workspace')} className="mesh-mode"
        value={mode} disabled={disabled}
        options={names.flatMap(key => groups[key].map(value => ({
          value, label: t('mesh.' + value), groupLabel: t('mesh.' + key)
        })))}
        onChange={go} />
      <div className="desk-groups">
        {names.map((key,index)=><ModelToolButton key={key} icon={icons[index]} label={t('mesh.'+key)}
          data-group={key} showLabel={index<5} disabled={disabled} aria-pressed={group===key}
          onClick={()=>go(key)}/>)}
      </div>
      {groups[group].length>1 && <div className="desk-modes">
        {groups[group].map(key=><button key={key} type="button" disabled={disabled} data-mode={key}
          aria-pressed={mode===key} onClick={()=>go(key)}>{t('mesh.'+key)}</button>)}
      </div>}
      <ModelToolButton icon={ListChecks} showLabel label={t('workbench.section.changes.label')} data-dirty={dirty||undefined}
        aria-pressed={desk.panel==='changes'} onClick={()=>update({panel:desk.panel==='changes'?'':'changes'})}/>
      <ModelToolButton icon={Focus} label={t('desk.auto')} aria-pressed={!!settings.frame}
        onClick={()=>save({...settings,frame:!settings.frame})}/>
      <ModelToolButton icon={Rows3} label={t(settings.comfortable?'desk.compact':'desk.comfortable')}
        aria-pressed={!!settings.comfortable} onClick={()=>save({...settings,comfortable:!settings.comfortable})}/>
      <ModelToolButton icon={PanelRight} aria-controls={meshModes.includes(mode)?'mesh-inspector':'model-inspector'} label={t('modelWorkspace.inspector')} aria-pressed={desk.inspector}
        onClick={()=>update({inspector:!desk.inspector})}/>
    </>}
    <ModelToolButton icon={focus?Minimize2:Maximize2} label={label} title={label+' (Ctrl+Space)'}
      aria-keyshortcuts="Control+Space" showLabel={focus} onClick={()=>maximize(!focus)}/>
  </nav>;
}

export function DockHandle({ bottom=false, update }: {bottom?:boolean;update:Desk['update']}) {
  const { t } = useLocalization();
  const drag = useRef<{at:number;size:number} | null>(null);
  const resize = (size?:number) => update(bottom ? {bottom:size} : {left:size});
  const measure = (node: HTMLElement) => bottom ? node.parentElement!.offsetHeight : node.parentElement!.offsetWidth;
  const clamp = (n:number) => Math.max(80,Math.min(n,bottom?window.innerHeight*.5:window.innerWidth*.38));
  const label = t(bottom?'desk.resizeTime':'desk.resizeTree');
  return <div role="separator" aria-label={label} title={label} tabIndex={0}
    aria-orientation={bottom?'horizontal':'vertical'} className={bottom?'desk-horizontal':'desk-vertical'}
    onPointerDown={e=>{
      if (e.button!==0 || !e.isPrimary) return;
      e.currentTarget.setPointerCapture(e.pointerId);
      drag.current={at:bottom?-e.clientY:e.clientX,size:measure(e.currentTarget)};
    }}
    onPointerMove={e=>{
      if(drag.current && e.currentTarget.hasPointerCapture(e.pointerId))
        resize(clamp(drag.current.size+(bottom?-e.clientY:e.clientX)-drag.current.at));
    }}
    onLostPointerCapture={()=>{drag.current=null;}} onDoubleClick={()=>resize()}
    onKeyDown={e=>{
      if(e.key==='Enter') resize();
      else if(e.key===(bottom?'ArrowUp':'ArrowRight')) resize(clamp(measure(e.currentTarget)+16));
      else if(e.key===(bottom?'ArrowDown':'ArrowLeft')) resize(clamp(measure(e.currentTarget)-16));
      else return;
      e.preventDefault();
    }}/>;
}

export const ReviewTarget = createContext<HTMLDivElement|null>(null);
export function DraftReview({label,children}:{label:string;children:ReactNode}) {
  const panel=useContext(ReviewTarget);
  return panel && children ? createPortal(<section><h4>{label}</h4>{children}</section>,panel) : null;
}
