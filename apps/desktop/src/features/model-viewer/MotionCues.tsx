/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useEffect, useMemo, useRef, useState } from 'react';
import { z } from 'zod';
import type { ProjectPaths } from '../../bridge/contracts';
import { useLocalization } from '../../localization';
import { SoundPlayer } from '../sound-studio/SoundPlayer';
import { closeSoundCatalog, loadSoundCatalog, loadSoundMedia, soundRequest, type SoundEntry } from '../sound-studio/soundStudioBridge';
import type { Sheet } from './motion';

type Marker = Sheet['markers'][number];
const keyOf = (s: SoundEntry) => JSON.stringify([s.bank,s.identifier]);
export function crossed(previous: number | undefined, frame: number, at: number) {
  if (previous === undefined) return frame === at;
  return previous > frame ? at > previous || at <= frame : previous < at && frame >= at;
}

function Sample({ paths, token, sample, frame, playing, markers }: {
  paths: ProjectPaths; token: string; sample: SoundEntry; frame: number; playing: boolean; markers: Marker[];
}) {
  const { t } = useLocalization();
  const [player,ready] = useState<SoundPlayer>();
  const [failed,error] = useState(false);
  const previous = useRef<number | undefined>(undefined);
  useEffect(() => {
    const abort = new AbortController();
    ready(undefined); error(false);
    const active = new SoundPlayer(sample.size, sample.bank.toLowerCase().endsWith('.wav'));
    active.onReady = () => { if (!abort.signal.aborted) ready(active); };
    active.onError = () => { if (!abort.signal.aborted) error(true); };
    void loadSoundMedia(paths, token, sample, abort.signal, active.worker).catch(() => {
      active.dispose(); if (!abort.signal.aborted) error(true);
    });
    return () => { abort.abort(); active.dispose(); };
  }, [paths,token,sample]);
  const play = () => {
    if (!player) return;
    player.stop();
    void player.play().catch(() => error(true));
  };
  useEffect(() => {
    if (playing && markers.some(m => m.sound === keyOf(sample) && crossed(previous.current,frame,m.frame))) play();
    if (!playing && previous.current !== undefined) player?.stop();
    previous.current = playing ? frame : undefined;
  }, [frame,playing,player,markers,sample]);
  return <div className="motion-controls">
    <button type="button" disabled={!player || failed} onClick={play}>{t('soundStudio.play')} · {sample.name || sample.identifier}</button>
    <button type="button" disabled={!player} onClick={() => player?.stop()}>{t('soundStudio.stop')}</button>
    {failed && <PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('motion.error')} />}
  </div>;
}

export function MotionCues({ paths, markers, frame, playing, add }: {
  paths: ProjectPaths; markers: Marker[]; frame: number; playing: boolean; add: (m: Marker) => void;
}) {
  const { t } = useLocalization();
  const [token,connect] = useState('');
  const [sounds,set] = useState<SoundEntry[]>();
  const [failed,error] = useState(false);
  const [query,search] = useState('');
  const [id,select] = useState(-1);
  const pathKey = JSON.stringify(paths);
  const scope: ProjectPaths = useMemo(() => JSON.parse(pathKey), [pathKey]);
  useEffect(() => {
    set(undefined); error(false);
    if (!token) return;
    const abort = new AbortController();
    void loadSoundCatalog(scope,token,abort.signal,()=>{}).then(all => {
      if (!abort.signal.aborted) set(all.filter(s => s.status === 'sample' && s.size > 0 && s.size <= 16777216));
    }).catch(() => { if (!abort.signal.aborted) error(true); });
    const heartbeat = setInterval(() => { void soundRequest(scope,token,'status',z.unknown()).catch(()=>{}); },30000);
    return () => { abort.abort(); clearInterval(heartbeat); void closeSoundCatalog(scope,token).catch(()=>{}); };
  }, [scope,token]);
  const matches = useMemo(() => sounds?.filter(s => [s.name,s.identifier,s.category,s.bank].join(' ').toLowerCase()
    .includes(query.toLowerCase())).slice(0,100) ?? [],[sounds,query]);
  const selected = matches.find(s=>s.id===id) ?? matches[0];
  const cues = useMemo(() => {
    const ids = new Set(markers.flatMap(m=>m.sound?[m.sound]:[]));
    const found = new Map<string,SoundEntry>();
    for (const s of sounds ?? []) if (ids.has(keyOf(s))) found.set(keyOf(s),s);
    return { found, ids };
  }, [sounds,markers]);
  const preview = [...cues.found.values()].slice(0,4);
  if (selected && !cues.ids.has(keyOf(selected))) preview.push(selected);
  return <>
    <div className="motion-controls"><button type="button" aria-pressed={!!token}
      onClick={()=>connect(token?'':crypto.randomUUID().replaceAll('-',''))}>{t('mesh.soundLibrary')}</button>
      {token && !sounds && <small>{t(failed?'motion.error':'modelViewer.loading')}</small>}
    </div>
    {sounds && <>
      <div className="motion-controls">
        <input type="search" value={query} aria-label={t('mesh.soundLibrary')} onChange={e=>search(e.target.value)}/>
        <CatalogOptionInput site="motion-sound" label={t('mesh.sound')}
          value={selected?.id??-1}
          options={matches.map(s => ({ value: s.id, label: (s.name || s.identifier) + ' · ' + s.bank }))}
          onChange={choiceValue => select(+choiceValue)} />
        <button type="button" disabled={!selected || markers.length>=1024 || (cues.ids.size>=4&&!cues.ids.has(keyOf(selected)))}
          onClick={()=>add({kind:'sound',frame,name:(selected.name||selected.identifier).slice(0,128),sound:keyOf(selected)})}>+ {frame}</button>
      </div>
      {cues.ids.size > cues.found.size && <PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('motion.unbound')} />}
      {preview.map(sample=><Sample key={sample.id} {...{paths:scope,token,sample,frame,playing,markers}}/>)}
    </>}
  </>;
}
