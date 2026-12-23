/* SPDX-License-Identifier: GPL-3.0-only */
import { TimelinePosition } from './TimelinePosition';
import { DockHandle, type Desk } from './ModelDesk';
import { ChevronDown, ChevronUp, Flag, Pause, Play, Repeat, RotateCcw, StepBack, StepForward } from 'lucide-react';
import { useEffect, useState } from 'react';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useLocalization } from '../../localization';
import { ModelToolButton, ModelToolCheckbox } from './ModelToolButton';
import { ModelBookmarks, useModelBookmarks } from './ModelBookmarks';
import { ModelFrameInput } from './ModelWorkspaceTools';
import type { useModelViewport } from './useModelViewport';

export function ModelTimeline({ viewer, editing, onAnimation, sheetTarget, desk }: {
  desk?: Desk;
  sheetTarget?: (node: HTMLDivElement | null) => void;
  viewer: ReturnType<typeof useModelViewport>; editing: boolean; onAnimation: (clip: string) => void;
}) {
  const { t } = useLocalization();
  const { info, playing, playback, position } = viewer;
  const expanded=desk?.docks.expanded??true;
  const setExpanded=(expanded:boolean)=>desk?.update({expanded});
  const [markersOpen, setMarkersOpen] = useState(false);
  const clipKey = JSON.stringify([info?.clip, info?.frameRate, info?.frames]);
  const markers = useModelBookmarks<number>(clipKey, editing);
  useEffect(() => { if (!editing) setMarkersOpen(false); }, [editing]);
  const [loop, setLoop] = useState(false);
  const [speed, setSpeed] = useState('1');
  const [range, setRange] = useState([0, 0]);
  useEffect(() => {
    const saved = viewer.settings;
    setLoop(Boolean(saved?.loop ?? info?.looped));
    setSpeed(String(saved?.speed ?? 1));
    const rate = info?.frameRate ?? 1;
    setRange([Math.round((saved?.rangeStart ?? 0)*rate), saved?.rangeEnd === undefined ? (info?.frames ?? 1)-1 : Math.round(saved.rangeEnd*rate)]);
  }, [info?.clip, info?.frames, info?.looped]);
  if (!info) return null;

  const last = info.frames - 1;
  const frame = Math.min(last, Math.round(position * info.frameRate));
  const inRange = (value: number) => value >= range[0] && value <= range[1];
  const seekFrame = async (value: number) => {
    if (playing) await playback('pause');
    await playback('seek', value / info.frameRate);
  };
  return <section className="model-timeline" data-expanded={expanded} aria-label={t('modelViewer.animation')}>
    {desk && expanded && info.clip && <DockHandle bottom update={desk.update}/>}
    {info.clips.length ? <div className="model-timeline__transport">
      {editing ? <ModelToolButton icon={expanded ? ChevronDown : ChevronUp} label={t('modelViewer.animation')}
        aria-expanded={expanded} aria-controls="model-timeline-track" onClick={() => setExpanded(!expanded)} />
        : <label htmlFor="model-animation">{t('modelViewer.animation')}</label>}
      <div className="model-timeline__clip">
        <SearchableOptionInput id="model-animation" ariaLabel={t('modelViewer.animation')} disabled={false} isFiniteCatalog localizeOptions={false}
          portalMenu={!editing} value={info.clip ?? 'rest'} onChange={onAnimation}
          options={[{ value: 'rest', label: t('modelViewer.rest') }, ...info.clips.map(id => ({ value: id, label: id }))]} />
      </div>
      <div className="model-timeline__playback">
        <ModelToolButton icon={RotateCcw} label={t('modelViewer.restart')} disabled={!info.clip} onClick={() => void playback('restart')} />
        {editing ? <ModelToolButton icon={StepBack} label={t('modelWorkspace.previousFrame')} disabled={!info.clip} onClick={() => void playback('previousFrame')} /> : null}
        <ModelToolButton icon={playing ? Pause : Play} label={t(playing ? 'modelViewer.pause' : 'modelViewer.play')} disabled={!info.clip}
          aria-pressed={playing} onClick={() => void playback(playing ? 'pause' : 'play')} />
        {editing ? <ModelToolButton icon={StepForward} label={t('modelWorkspace.nextFrame')} disabled={!info.clip} onClick={() => void playback('nextFrame')} /> : null}
        <ModelToolCheckbox icon={Repeat} label={t('modelViewer.loop')} title={loop ? t('modelViewer.loop') : t('modelViewer.once')}
          checked={loop} disabled={!info.clip} onChange={event => { setLoop(event.target.checked); void playback('loop', event.target.checked ? 1 : 0); }} />
      </div>
      <div className="model-timeline__settings">
        <SearchableOptionInput id="model-speed" ariaLabel={t('modelViewer.speed')} disabled={!info.clip} isFiniteCatalog localizeOptions={false}
          portalMenu={!editing} value={speed} onChange={value => { setSpeed(value); void playback('speed', Number(value)); }}
          options={['0.25', '0.5', '1', '1.5', '2', '4'].map(value => ({ value, label: `${value}x` }))} />
        {editing && info.clip ? <ModelFrameInput label={t('modelWorkspace.frame')} min={0} max={last}
          value={frame} onCommit={seekFrame} /> : null}
        {editing && info.clip ? <ModelToolButton icon={Flag} label={t('modelWorkspace.markers')}
          aria-expanded={expanded && markersOpen} aria-controls="model-markers"
          onClick={() => { setMarkersOpen(!expanded || !markersOpen); setExpanded(true); }} /> : null}
      </div>
    </div> : <p>{t('modelViewer.noAnimations')}</p>}
    <div id="model-timeline-track" className="model-timeline__track" hidden={!info.clip || (editing && !expanded)}>
      <label htmlFor="model-seek"><span className="model-sr">{t('modelViewer.position')}</span> {position.toFixed(2)} / {info.duration.toFixed(2)} s</label>
      <div className="model-timeline__scrub">
        <input id="model-seek" type="range" min="0" max={info.duration || 1} step="0.01" value={position}
          onChange={event => void playback('seek', Number(event.target.value))} />
        <div className="model-timeline__ticks">{markers.items.map(({ name, value }) =>
          <TimelinePosition key={name} left={100 * value / Math.max(last, 1) + '%'}>
            <button type="button" title={name} aria-label={name} className="model-timeline__marker"
              disabled={!inRange(value)} onClick={() => void seekFrame(value)} />
          </TimelinePosition>)}</div>
      </div>
      {editing ? <div className="model-timeline__range">
        {['rangeStart', 'rangeEnd'].map((key, i) => <ModelFrameInput key={key} label={t(`modelWorkspace.${key}`)}
          min={i ? range[0] : 0} max={i ? last : range[1]} value={range[i]}
          onCommit={value => {
            setRange(old => old.map((v, index) => index === i ? value : v));
            void playback(key, value / info.frameRate);
          }} />)}
      </div> : null}
    </div>
    {editing && info.clip && expanded && markersOpen ? <div id="model-markers">
      <ModelBookmarks key={clipKey} {...markers} label={t('modelWorkspace.markers')} capture={() => frame}
        disabled={!inRange(frame)} available={inRange} apply={seekFrame} describe={String} />
    </div> : null}
    {editing && expanded && <div className="desk-sheets" ref={sheetTarget} />}
    {info.warnings.map(warning => <p key={warning} role="status">{t(`modelViewer.warning.${warning}`)}</p>)}
  </section>;
}
