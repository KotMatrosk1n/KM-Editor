/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useLocalization } from '../../localization';
import { loadMesh, resume } from './mesh';
import type { Rig, Sheet } from './motion';
import type { MotionProps } from './MotionEditor';
import { correct } from './motionTools';
import { regions, type Region, analyzeGround } from './groundAnalysis';

type Props = Pick<MotionProps, 'paths' | 'model' | 'assets' | 'viewer'> & { rig: Rig; sheet: Sheet; update: (s: Sheet) => void };
type Report = Awaited<ReturnType<typeof analyzeGround>>;
export function MotionGround({ paths, model, assets, viewer, rig, sheet, update }: Props) {
  const { t } = useLocalization();
  const [report, setReport] = useState<Report>();
  const [status, setStatus] = useState<'busy' | 'error'>();
  const [filter, setFilter] = useState<Region>();
  const run = useRef(0);
  const geometry = useMemo(() => assets?.filter(a => a.geometry).map(a => a.geometry).join(), [assets]);
  useEffect(() => {
    setReport(undefined);
    setStatus(undefined);
    return () => { run.current++; };
  }, [rig, sheet.layers, geometry, model, filter]);
  async function scan() {
    if (status === 'busy') {
      run.current++;
      setStatus(undefined);
      return;
    }
    const id = ++run.current;
    setReport(undefined);
    setStatus('busy');
    const cancelled = () => id !== run.current;
    try {
      const { files: [base] } = await loadMesh(paths, model);
      if (cancelled()) return;
      const draft = resume(base, assets?.find(a => a.asset === base.id)?.geometry ?? assets?.find(a => a.asset === base.descriptor?.id)?.geometry);
      const result = await analyzeGround(rig, sheet, base, draft, cancelled, filter);
      if (!cancelled()) { setReport(result); setStatus(undefined); }
    } catch { if (!cancelled()) setStatus('error'); }
  }
  async function jump(frame: number) {
    try {
      await viewer.playback('pause');
      await viewer.playback('seek', frame / rig.clip.rate);
    } catch { setStatus('error'); }
  }
  return <details className="motion-ground">
    <summary>{t('motion.ground')}</summary>
    <small>{t('motion.groundHint')}</small>
    <div className="motion-controls">
      <CatalogOptionInput site="motion-ground-region" label={t('tools.region')}
        value={filter ?? ''} emptyOptionLabel={t('tools.all')}
        options={regions.map(value => ({ value, label: t('tools.' + value) }))}
        onChange={choiceValue => setFilter(choiceValue as Region || undefined)} />
      <button type="button" onClick={() => void scan()}>{t(status === 'busy' ? 'motion.stopScan' : 'motion.scan')}</button>
      {status === 'error' && <PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('motion.error')} />}
    </div>
    {report && <div role="status">{(['clip', 'added', 'slide', 'hover'] as const).map(key => {
      const { frame, amount, region } = report[key];
      return <div key={key} className="motion-controls">
        <span>{t('motion.ground.' + key)}{region && Math.abs(amount) >= .005 && ' · '+t('tools.'+region)}</span>
        <strong>{(Math.abs(amount) < .005 ? 0 : amount).toFixed(2)}%</strong>
        {Math.abs(amount) >= .005 && <button type="button" onClick={() => void jump(frame)}>
          {t('modelWorkspace.frame')} {frame}
        </button>}
      </div>;
    })}
      <small>{t('tools.correctionHelp')}</small>
      <div className="motion-controls">{(['lift','clearance','slide'] as const).map(mode=>
        <button type="button" key={mode} disabled={sheet.layers.length>=64 || !report.corrections.some(c=> mode==='slide' ? Math.hypot(c.x,c.z)>1e-6 : Math.abs(c[mode])>1e-6)}
          onClick={()=>{try {
            const layer = correct(rig,sheet,report,mode,t('tools.'+mode));
            update({...sheet,layers:[...sheet.layers,layer]});
          } catch { setStatus('error'); }}}>{t('tools.'+mode)}</button>)}</div>
    </div>}
  </details>;
}
