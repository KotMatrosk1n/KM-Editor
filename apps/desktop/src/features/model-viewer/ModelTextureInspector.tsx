/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { memo, useEffect, useMemo, useRef, useState } from 'react';
import type { ProjectPaths } from '../../bridge/contracts';
import { LoadingProgress } from '../../components/LoadingProgress';
import { useLocalization } from '../../localization';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { cancelled, useModelFailure } from './useModelFailure';
import { Columns2, Download, X } from 'lucide-react';
import { ModelToolButton } from './ModelToolButton';
import { exportTexturePng, loadModelTextures, loadTextureImage, type ModelTexture, type TextureRule } from './modelTextureBridge';

export type ModelUv = { vertices: [number, number][]; indices: number[] };
export function ModelTextureInspector({ paths, model, texture, changes, original, uv, split, onPick, onSplit, onClose }: {
  onPick?: (color: string, pixel: number) => void;
  original: boolean; split: boolean; onSplit: () => void;
  paths: ProjectPaths; model: string; texture: ModelTexture; changes: TextureRule[]; uv: ModelUv[]; onClose: () => void;
}) {
  const { t } = useLocalization();
  const canvas = useRef<HTMLCanvasElement>(null), area = useRef<HTMLDivElement>(null);
  const [loaded, setLoaded] = useState<{ texture: ModelTexture; pixels: Uint8ClampedArray; data: string } | null>(null);
  const pixels = loaded?.texture === texture ? loaded.pixels : null;
  const [error, setError] = useState<string | null>(null), [channel, setChannel] = useState('rgba'), [showUv, setShowUv] = useState(false);
  useModelFailure(error, t('modelViewer.texture.error'));
  const [zoom, setZoom] = useState(1), [pan, setPan] = useState({ x: 0, y: 0 });
  const drag = useRef<{ x: number; y: number; pan: { x: number; y: number } } | null>(null);
  const autoFit = useRef(true);
  const pathKey = JSON.stringify(paths), changesKey = useMemo(() => JSON.stringify(changes), [changes]);
  const fit = () => { autoFit.current = true; const bounds = area.current?.getBoundingClientRect(); if (bounds) setZoom(Math.max(.01, Math.min((bounds.width - 32)/texture.width, (bounds.height - 32)/texture.height))); setPan({ x: 0, y: 0 }); };
  useEffect(() => {
    fit();
    const observer = new ResizeObserver(() => { if (autoFit.current) fit(); });
    if (area.current) observer.observe(area.current);
    return () => observer.disconnect();
  }, [texture]);
  useEffect(() => {
    let live = true; setLoaded(null); setError(null);
    const load = async () => {
      const source: ProjectPaths = JSON.parse(pathKey);
      if (original && source.outputRootPath) {
        source.outputRootPath = null;
        const match = (await loadModelTextures(source, model)).find(item => item.id === texture.id);
        if (!match || !live) throw Error('texture');
        return loadTextureImage(source, model, match, []);
      }
      return loadTextureImage(source, model, texture, JSON.parse(changesKey));
    };
    const timer = setTimeout(() => void load().then(image => {
      if (!live) return;
      const data = Uint8ClampedArray.from(atob(image.pixels), c => c.charCodeAt(0));
      if (image.width !== texture.width || image.height !== texture.height || data.length !== image.width * image.height * 4) throw Error('texture');
      setLoaded({ texture, pixels: data, data: image.pixels });
    }).catch(cause => { if (live && !cancelled(cause)) setError('KM-MODEL-TEXTURE-PREVIEW-FAILED'); }), changesKey === '[]' ? 0 : 140);
    return () => { live = false; clearTimeout(timer); };
  }, [pathKey, model, texture, changesKey, original]);
  useEffect(() => {
    if (!pixels) return;
    const context = canvas.current?.getContext('2d'); if (!context) return;
    const data = new Uint8ClampedArray(pixels);
    if (channel !== 'rgba') for (let i = 0; i < data.length; i += 4) {
      if (channel !== 'rgb') data.fill(pixels[i + 'rgba'.indexOf(channel)], i, i + 3);
      data[i + 3] = 255;
    }
    context.putImageData(new ImageData(data, texture.width, texture.height), 0, 0);
  }, [pixels, channel, texture]);
  const exportImage = () => {
    if (pixels && loaded) void exportTexturePng(texture, loaded.data).catch(cause => { if (!cancelled(cause)) setError('KM-MODEL-TEXTURE-EXPORT-FAILED'); });
  };
  return <section className="model-texture-inspector" aria-label={t('modelWorkspace.inspectTexture')}>
    <div className="model-workspace__bar">
      <ModelToolButton icon={Columns2} label={t('modelWorkspace.splitView')} aria-pressed={split} onClick={onSplit} />
      <strong title={texture.id} data-localization-ignore="true">{texture.id.split('/').at(-1)}</strong>
      <button type="button" onClick={fit}>{t('modelWorkspace.fitTexture')}</button>
      <button type="button" onClick={() => { autoFit.current = false; setZoom(1); setPan({ x: 0, y: 0 }); }}>100%</button>
      <SearchableOptionInput id="model-image-channel" ariaLabel={t('modelWorkspace.channel')} disabled={false} isFiniteCatalog localizeOptions={false} value={channel} onChange={setChannel}
        options={['rgba', 'rgb', 'r', 'g', 'b', 'a'].map(value => ({ value, label: value.toUpperCase() }))} />
      <label><input type="checkbox" checked={showUv} disabled={!uv.length} onChange={event => setShowUv(event.target.checked)} />{t('modelWorkspace.uvOverlay')}</label>
      <ModelToolButton icon={Download} label={t('modelWorkspace.exportTexture')} disabled={!pixels} onClick={exportImage} />
      <ModelToolButton icon={X} label={t('modelWorkspace.backToModel')} onClick={onClose} />
    </div>
    {!pixels && !error ? <LoadingProgress className="is-compact" operationKey={model} label={t('modelViewer.loading')} /> : null}
    <div className="model-texture-inspector__area" ref={area} tabIndex={0} aria-label={t('modelWorkspace.textureNavigation')}
      onWheel={event => { autoFit.current = false; setZoom(old => Math.max(.02, Math.min(32, old * Math.exp(-event.deltaY * .001)))); }}
      onPointerDown={event => { event.currentTarget.setPointerCapture(event.pointerId); drag.current = { x: event.clientX, y: event.clientY, pan }; }}
      onPointerMove={event => { if (drag.current) { autoFit.current = false; setPan({ x: drag.current.pan.x + event.clientX - drag.current.x, y: drag.current.pan.y + event.clientY - drag.current.y }); } }}
      onPointerUp={event => {
        const start = drag.current, rect = canvas.current?.getBoundingClientRect();
        drag.current = null;
        if (!pixels || !rect || !start || !onPick || original || Math.hypot(event.clientX-start.x,event.clientY-start.y) > 3) return;
        const x = Math.floor((event.clientX-rect.left)*texture.width/rect.width), y = Math.floor((event.clientY-rect.top)*texture.height/rect.height);
        if (x < 0 || x >= texture.width || y < 0 || y >= texture.height) return;
        const i = y*texture.width+x;
        if (pixels[i*4+3]) onPick('#'+Array.from(pixels.slice(i*4,i*4+3), v => v.toString(16).padStart(2,'0')).join(''), i);
      }} onPointerCancel={() => { drag.current = null; }}
      onKeyDown={event => { if (event.key.startsWith('Arrow') || '+-='.includes(event.key)) autoFit.current = false; if (event.key === '0') fit(); if (event.key === '+' || event.key === '=') setZoom(z => Math.min(32,z*1.2)); if (event.key === '-') setZoom(z => Math.max(.02,z/1.2));
        if (event.key.startsWith('Arrow')) { event.preventDefault(); setPan(p => ({ x: p.x + (event.key === 'ArrowRight' ? 20 : event.key === 'ArrowLeft' ? -20 : 0), y: p.y + (event.key === 'ArrowDown' ? 20 : event.key === 'ArrowUp' ? -20 : 0) })); } }}>
      {error ? <PublishedInlineEditorError domain="workflow.modelTextures" message={t('modelViewer.texture.error')} /> : null}
      <div className="model-texture-inspector__image" style={{ width: texture.width, height: texture.height, transform: `translate(-50%, -50%) translate(${pan.x}px, ${pan.y}px) scale(${zoom})` }}>
        <canvas key={texture.id} ref={canvas} hidden={!pixels} width={texture.width} height={texture.height} />
        {showUv && pixels ? <TextureOverlay uv={uv} /> : null}
      </div>
    </div>
    <small>{t('modelWorkspace.textureNavigation')} · {texture.width} × {texture.height} · {Math.round(zoom * 100)}%</small>
  </section>;
}

// Keep large triangle paths stable during playback, panning and zooming.
const TextureOverlay = memo(function TextureOverlay({ uv }: { uv: ModelUv[] }) {
  return <svg viewBox="0 0 1 1" preserveAspectRatio="none" aria-hidden="true">
    {uv.map(({ vertices, indices }, index) => {
      const segments: string[] = [];
      for (let i = 0; i < indices.length; i += 3) {
        const a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
        if (a && b && c) segments.push('M' + a.join(',') + 'L' + b.join(',') + 'L' + c.join(',') + 'Z');
      }
      return <path key={index} fill="none" stroke="#ffcd48" vectorEffect="non-scaling-stroke" strokeWidth="1" d={segments.join('')} />;
    })}
  </svg>;
});
