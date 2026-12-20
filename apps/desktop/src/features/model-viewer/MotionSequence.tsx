/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useRef, useState } from 'react';
import { useLocalization } from '../../localization';
import { useProjectSection } from './ModelEditHistory';
import type { MotionProps } from './MotionEditor';

// Audition a user-defined order. This never infers or writes a controller transition.
export function MotionSequence({ viewer, onAnimation }: Pick<MotionProps, 'viewer' | 'onAnimation'>) {
  const { t } = useLocalization();
  const [items, setItems] = useState<string[]>([]);
  const [step, setStep] = useState(-1);
  const [blend, setBlend] = useState(160);
  const [running, setRunning] = useState(false);
  const { info, playing, position, error } = viewer;
  const clip = info?.clip;
  const next = items[step];
  const play = useRef(viewer.playback);
  play.current = (action, value) => viewer.playback(action, value, true);
  const stop = () => { setRunning(false); setStep(-1); };
  useProjectSection('sequence', () => ({items,blend}), value => {
    stop(); setItems(value.items); setBlend(value.blend);
  }, items.length || blend !== 160 ? JSON.stringify([items,blend]) : undefined);
  const active = step >= 0;
  useEffect(() => {
    if (!active) return;
    viewer.audition.current = true;
    return () => {
      viewer.audition.current = false;
      void play.current('blend', 0).then(() => viewer.reset.current()).catch(() => {});
    };
  }, [active, blend]);
  useEffect(() => {
    if (!next || next === clip || running) return;
    let live = true;
    void play.current('blend', blend / 1000).then(() => {
      if (live) onAnimation(next);
    }).catch(() => { if (live) stop(); });
    return () => { live = false; };
  }, [step, next, blend]);
  useEffect(() => {
    if (!next || clip !== next || !info) return;
    let live = true;
    const start = async () => {
      await play.current('blend', blend / 1000);
      if (live) await play.current('loop', 0);
      if (live) await play.current('rangeStart', 0);
      if (live) await play.current('rangeEnd', info.duration);
      if (live) await play.current('restart');
      if (live) setRunning(true);
    };
    void start().catch(() => { if (live) stop(); });
    return () => {
      live = false;
    };
  }, [step, next, clip]);
  useEffect(() => {
    if (error || (running && clip !== next)) { stop(); return; }
    if (!running || !info || playing || position + .0001 < info.duration) return;
    setRunning(false);
    setStep(step + 1 < items.length ? step + 1 : -1);
  }, [clip, next, running, playing, position, info, step, items, error]);
  return <details><summary>{t('motion.sequence')} · {items.length}</summary>
    <small>{t('motion.audition')}</small>
    <label className="motion-controls">{t('motion.blend')}
      <input type="range" min="0" max="1000" step="20" value={blend} disabled={active}
        onChange={event => setBlend(+event.target.value)} />
      <output>{blend} ms</output>
    </label>
    <div className="motion-controls">
      <button type="button" disabled={!clip || step >= 0 || items.length >= 64} onClick={() => clip && setItems([...items, clip])}>+ {t('modelViewer.animation')}</button>
      <button type="button" disabled={!items.length} aria-pressed={step >= 0} onClick={() => {
        if (step >= 0) { stop(); void play.current('pause'); }
        else setStep(0);
      }}>{t(step >= 0 ? 'modelViewer.pause' : 'modelViewer.play')}</button>
    </div>
    {active && info && <div className="motion-controls">
      <input aria-label={t('modelViewer.position')} type="range" min="0" max={info.duration} step={1/info.frameRate} value={position}
        onChange={event => {
          const time = +event.target.value;
          void play.current('pause').then(() => play.current('seek',time));
        }} />
      <button type="button" onClick={() => void play.current(playing ? 'pause' : 'play')}>{t(playing ? 'modelViewer.pause' : 'modelViewer.play')}</button>
    </div>}
    {items.map((id, i) => <div key={i} className="motion-controls">
      <button type="button" aria-pressed={step === i} onClick={() => {
        if (!active) onAnimation(id);
        else if (i === step) void play.current('restart');
        else { setRunning(false); setStep(i); }
      }}>{i + 1}. {id}</button>
      <button type="button" disabled={step >= 0} onClick={() => setItems(items.filter((_, j) => j !== i))}>{t('motion.delete')}</button>
    </div>)}
  </details>;
}
