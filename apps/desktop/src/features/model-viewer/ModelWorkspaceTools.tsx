/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useMemo, useRef, useState } from 'react';
import {
  Bookmark, Box, ChartNoAxesColumn, ChevronDown, Focus, Gamepad2, History, LampDesk, Orbit, PanelRight,
  Redo2, RotateCcw, ScanEye, SplitSquareHorizontal, Undo2, Waypoints
} from 'lucide-react';
import { ContextHelp } from '../../components/ContextHelp';
import { ModelToolButton, ModelToolCheckbox } from './ModelToolButton';
import { useLocalization } from '../../localization';
import { useModelHistory } from './ModelEditHistory';
import { ModelBookmarks, useModelBookmarks } from './ModelBookmarks';
import type { CameraView, ModelViewOptions } from './useModelViewport';

export function ModelFrameInput({ label, value, min, max, onCommit }: { label: string; value: number; min: number; max: number; onCommit: (value: number) => void }) {
  const [text, setText] = useState<string | null>(null);
  const commit = () => {
    if (text !== null && text.trim() !== '') { const number = Number(text); if (Number.isInteger(number) && number >= min && number <= max) onCommit(number); }
    setText(null);
  };
  return <label className="model-frame"><span>{label}</span><input type="number" step="1" min={min} max={max} value={text ?? String(value)}
    onChange={event => setText(event.target.value)} onBlur={commit}
    onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); commit(); } if (event.key === 'Escape') setText(null); }} /></label>;
}

export function ModelWorkspaceTools({ ready, disabled, original, onCompare, onModes, comparing, options, onOptions, camera, bookmark, projection, stats, onStats, inGame, onLighting, orientation, historyOpen, onHistory, inspectorOpen, onInspector }: {
  ready: boolean; disabled: boolean; original: boolean; onModes: () => void; comparing: boolean; onCompare: () => void; options: ModelViewOptions;
  onOptions: (options: ModelViewOptions) => void; camera: (action: string) => Promise<void>; stats: boolean; onStats: (value: boolean) => void;
  bookmark: (view?: CameraView) => Promise<CameraView>; projection: boolean;
  orientation: { yaw: number; pitch: number };
  inspectorOpen: boolean; onInspector: () => void;
  historyOpen: boolean; onHistory: () => void;
  inGame: boolean; onLighting: (inGame: boolean) => void;
}) {
  const { t } = useLocalization(), history = useModelHistory();
  const views = useModelBookmarks<CameraView>();
  const [bookmarksOpen, setBookmarksOpen] = useState(false), [modesOpen, setModesOpen] = useState(false);
  const modeButton = useRef<HTMLButtonElement>(null);
  const modeList = useRef<HTMLDivElement>(null);
  useEffect(() => { if (modesOpen) modeList.current?.querySelector<HTMLElement>('[aria-selected="true"]')?.focus(); }, [modesOpen]);
  const modes = ['lit', 'baseColor', 'normals', 'roughness', 'metallic', 'occlusion', 'masks', 'rawColor', 'tint'];
  const displayLabel = t(options.display === 0 ? 'modelWorkspace.displayMode' : `modelWorkspace.${modes[options.display]}`);
  return <><div className="model-workspace__bar" role="group" aria-label={t('modelWorkspace.toolbar')}>
    <div className="model-workspace__tool-group">
      <div className="model-workspace__orientation" aria-label={t('modelWorkspace.cameraView')}>
        {([['sideRight','X',1,0,0],['sideLeft','X',-1,0,0],['top','Y',0,1,0],['bottom','Y',0,-1,0],['front','Z',0,0,1],['back','Z',0,0,-1]] as const).map(([action,axis,x,y,z]) => {
          const cx = Math.cos(orientation.yaw), sx = Math.sin(orientation.yaw), cy = Math.cos(orientation.pitch), sy = Math.sin(orientation.pitch);
          return <span key={action} style={{ left: `${50+(x*cx-z*sx)*35}%`, top: `${50-(-x*sx*sy+y*cy-z*cx*sy)*35}%`, zIndex: Math.round(10+x*sx*cy+y*sy+z*cx*cy) }}>
            <button type="button" title={t(`modelWorkspace.${action}`)} aria-label={t(`modelWorkspace.${action}`)} disabled={!ready} data-axis={axis}
              onClick={() => { void camera(action); }}>{x+y+z > 0 ? axis : '-'}</button></span>;
        })}
      </div>
      <ModelToolButton icon={Undo2} label={t('modelViewer.texture.undo')} title={`${t('modelViewer.texture.undo')} (Ctrl+Z)`}
        disabled={disabled || !history?.canUndo || original} onClick={() => history?.undo()} />
      <ModelToolButton icon={Redo2} label={t('modelWorkspace.redo')} title={`${t('modelWorkspace.redo')} (Ctrl+Shift+Z)`}
        disabled={disabled || !history?.canRedo || original} onClick={() => history?.redo()} />
      <ModelToolButton icon={History} label={t('modelWorkspace.history')} aria-pressed={historyOpen} onClick={onHistory} />
      <ModelToolButton icon={SplitSquareHorizontal} label={t(original ? 'modelWorkspace.showEdited' : 'modelWorkspace.showOriginal')}
        showLabel disabled={!ready || disabled} aria-pressed={original} onClick={onCompare} />
      <ModelToolButton icon={ChevronDown} label={t('modelWorkspace.compare')} disabled={!ready || disabled || original}
        aria-expanded={comparing} onClick={onModes} />
    </div>
    <div className="model-workspace__tool-group model-workspace__lighting">
      <ModelToolButton icon={LampDesk} label={t('modelWorkspace.studio')} showLabel disabled={!ready} aria-pressed={!inGame && options.display === 0}
        onClick={() => { onLighting(false); onOptions({ ...options, display: 0 }); }} />
      <ModelToolButton icon={Gamepad2} label={t('modelWorkspace.inGame')} showLabel disabled={!ready} aria-pressed={inGame && options.display === 0}
        title={t('modelWorkspace.inGameHelp')} onClick={() => { onLighting(true); onOptions({ ...options, display: 0 }); }} />
      <ModelToolButton icon={ScanEye} label={displayLabel} showLabel ref={modeButton} disabled={!ready} aria-haspopup="listbox"
        aria-expanded={modesOpen} aria-controls="model-display-modes" onClick={() => setModesOpen(!modesOpen)}>
        <ChevronDown size={12} aria-hidden="true" />
      </ModelToolButton>
      <ModelToolCheckbox icon={Waypoints} label={t('modelWorkspace.wireframe')} checked={options.wireframe} disabled={!ready}
        onChange={event => onOptions({ ...options, wireframe: event.target.checked })} />
    </div>
    <div className="model-workspace__tool-group">
      <ModelToolButton icon={projection ? Box : Orbit} label={t('modelWorkspace.orthographic')} disabled={!ready} aria-pressed={projection}
        onClick={() => { void camera(projection ? 'perspective' : 'orthographic'); }} />
      <ModelToolButton icon={Focus} label={t('modelViewer.frame')} disabled={!ready} onClick={() => void camera('frame')} />
      <ModelToolButton icon={RotateCcw} label={t('modelViewer.resetCamera')} disabled={!ready} onClick={() => void camera('reset')} />
      <ModelToolButton icon={Bookmark} label={t('modelWorkspace.cameraBookmarks')} disabled={!ready} aria-expanded={bookmarksOpen}
        aria-controls="model-camera-bookmarks" onClick={() => setBookmarksOpen(!bookmarksOpen)} />
      <ModelToolButton icon={ChartNoAxesColumn} label={t('modelWorkspace.statistics')} aria-pressed={stats} onClick={() => onStats(!stats)} />
    </div>
    <div className="model-workspace__tool-group">
      <ContextHelp label={t('modelViewer.viewport')}>{t('modelViewer.controls')}</ContextHelp>
      <ModelToolButton icon={PanelRight} label={t('modelWorkspace.inspector')} aria-pressed={inspectorOpen}
        aria-controls="model-inspector" onClick={onInspector} />
    </div>
  </div>{modesOpen ? <div ref={modeList} id="model-display-modes" className="model-workspace__modes" role="listbox" aria-label={t('modelWorkspace.displayMode')}
    onKeyDown={event => {
      if (event.key === 'Escape') { event.stopPropagation(); setModesOpen(false); modeButton.current?.focus(); }
      if (['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End'].includes(event.key)) {
        event.preventDefault(); const index = event.key === 'Home' ? 0 : event.key === 'End' ? modes.length-1 : (options.display + (['ArrowLeft','ArrowUp'].includes(event.key) ? modes.length-1 : 1)) % modes.length;
        onOptions({ ...options, display: index }); modeList.current?.querySelectorAll<HTMLElement>('[role="option"]')[index]?.focus();
      }
    }}>
    {modes.map((mode, index) => <button type="button" role="option" key={mode} tabIndex={options.display === index ? 0 : -1} aria-selected={options.display === index} onClick={() => { onOptions({ ...options, display: index }); setModesOpen(false); modeButton.current?.focus(); }}>{t(`modelWorkspace.${mode}`)}</button>)}
  </div> : null}
    {bookmarksOpen && ready ? <div id="model-camera-bookmarks">
      <ModelBookmarks {...views} label={t('modelWorkspace.cameraBookmarks')} capture={() => bookmark()}
        apply={async view => { await bookmark(view); }} />
    </div> : null}
  </>;
}
export function ModelHistoryPanel() {
  const { t } = useLocalization(), history = useModelHistory();
  return <section className="model-workspace__history"><h3>{t('modelWorkspace.history')}</h3><p>{t('modelWorkspace.historyHelp')}</p>
    {history?.entries.length ? <ol>{history.entries.map((label, i) => <li key={i} data-localization-ignore="true">{label}</li>)}</ol> : <p>{t('modelWorkspace.historyEmpty')}</p>}
  </section>;
}
export function ModelParts({ parts, options, onOptions, onMaterial, onSelect }: {
  parts: { id: number; name: string; material: string; triangles: number }[]; options: ModelViewOptions;
  onOptions: (options: ModelViewOptions) => void; onMaterial: () => void;
  onSelect: (part: number) => void;
}) {
  const { t } = useLocalization(), [search, setSearch] = useState('');
  const partKey = useMemo(() => JSON.stringify(parts), [parts]);
  const sets = useModelBookmarks<number[]>(partKey);
  const selected = parts.find(p => p.id === options.selected);
  return <section className="model-parts" aria-label={t('modelWorkspace.parts')}>
    <input id="model-part-search" aria-label={t('modelWorkspace.searchParts')} placeholder={t('modelWorkspace.searchParts')} type="search" value={search} onChange={event => setSearch(event.target.value)} />
    <div className="model-workspace__bar">
      <button type="button" disabled={!selected} onClick={() => onOptions({ ...options, hidden: parts.filter(p => p.id !== selected?.id).map(p => p.id) })}>{t('modelWorkspace.isolate')}</button>
      <button type="button" disabled={!options.hidden.length} onClick={() => onOptions({ ...options, hidden: [] })}>{t('modelWorkspace.showAll')}</button>
      <button type="button" disabled={!selected} onClick={onMaterial}>{t('modelWorkspace.editMaterial')}</button>
    </div>
    {parts.length ? <details>
      <summary>{t('modelWorkspace.visibilitySets')} ({sets.items.length})</summary>
      <ModelBookmarks {...sets} label={t('modelWorkspace.visibilitySets')} capture={() => options.hidden}
        describe={hidden => (parts.length - hidden.length) + ' / ' + parts.length}
        apply={hidden => onOptions({ ...options, hidden })} />
    </details> : null}
    <p>{t('modelWorkspace.partsHelp')}</p>
    <ul>{parts.filter(p => `${p.name} ${p.material}`.toLowerCase().includes(search.toLowerCase())).map(part => <li key={part.id}>
      <input type="checkbox" checked={!options.hidden.includes(part.id)} aria-label={t('modelWorkspace.partVisible', { name: part.name })}
        onChange={event => onOptions({ ...options, hidden: event.target.checked ? options.hidden.filter(id => id !== part.id) : [...options.hidden, part.id] })} />
      <button type="button" aria-pressed={part.id === options.selected} onClick={() => onSelect(part.id)} data-localization-ignore="true">
        <strong>{part.name}</strong><small>{part.material}</small>
      </button>
    </li>)}</ul>
  </section>;
}
