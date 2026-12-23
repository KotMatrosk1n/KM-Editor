/* SPDX-License-Identifier: GPL-3.0-only */
import { useState } from 'react';
import { RotateCcw, Trash2 } from 'lucide-react';
import { useLocalization } from '../../localization';
import { ModelToolButton } from './ModelToolButton';
import type { ModelPose, ModelViewOptions } from './useModelViewport';

export function ModelPoseControls({ bones, options, onOptions }: {
  bones: { name: string; parent: number }[]; options: ModelViewOptions; onOptions: (options: ModelViewOptions) => void;
}) {
  const { t } = useLocalization();
  const [query, setQuery] = useState('');
  const [name, setName] = useState('');
  const [poses, setPoses] = useState<Record<string, ModelPose>>({});
  const { skeleton = false, pose = [], bone = 0 } = options;
  if (!bones.length) return null;
  const depths: number[] = [];
  bones.forEach(({ parent }, i) => { depths[i] = (depths[parent] ?? -1) + 1; });
  const rotation = pose.find(([i]) => i === bone)?.[1] ?? [0, 0, 0];
  const update = (axis: number, angle: number) => {
    const next = pose.filter(([i]) => i !== bone);
    const values: [number, number, number] = [...rotation];
    values[axis] = angle;
    if (values.some(v => v !== 0)) next.push([bone, values]);
    onOptions({ ...options, pose: next });
  };
  return <details className="model-pose">
    <summary>{t('modelWorkspace.skeleton')} · {bones.length}</summary>
    <label className="model-compact-row"><input type="checkbox" checked={skeleton} onChange={() => onOptions({ ...options, skeleton: !skeleton, bone })} />{t('modelWorkspace.showBones')}</label>
    <input type="search" aria-label={t('modelWorkspace.findBone')} placeholder={t('modelWorkspace.findBone')} value={query} onChange={e => setQuery(e.target.value)} />
    <div className="model-bones">{bones.map(({ name }, i) => name.toLowerCase().includes(query.trim().toLowerCase()) ?
      <button type="button" key={i} aria-pressed={bone === i} data-localization-ignore="true"
        onClick={() => onOptions({ ...options, bone: i, skeleton: true })}>
        <span style={{ paddingInlineStart: Math.min(depths[i], 14)*10 }}>{pose.some(([index]) => index === i) ? '● ' : ''}{name}</span>
      </button> : null)}</div>
    <div className="model-compact-row">
      <strong className="model-flex" data-localization-ignore="true">{bones[bone]?.name}</strong>
      <ModelToolButton icon={RotateCcw} label={t('modelWorkspace.resetBone')} disabled={!pose.some(([i]) => i === bone)}
        onClick={() => onOptions({ ...options, pose: pose.filter(([i]) => i !== bone) })} />
      <button type="button" disabled={!pose.length} onClick={() => onOptions({ ...options, pose: [] })}>{t('modelWorkspace.resetPose')}</button>
    </div>
    {rotation.map((angle, i) => <label className="model-compact-row" key={i}>
      {'XYZ'[i]}<input type="range" className="model-flex" min="-180" max="180" value={angle} onChange={e => update(i, Number(e.target.value))} />
      <output>{angle}°</output>
    </label>)}
    <div className="model-compact-row">
      <input className="model-flex" type="text" maxLength={48} value={name} onChange={e => setName(e.target.value)}
        placeholder={t('modelWorkspace.poseName')} aria-label={t('modelWorkspace.poseName')} />
      <button type="button" disabled={!name.trim() || !pose.length || Object.hasOwn(poses,name.trim())}
        onClick={() => { setPoses({ ...poses, [name.trim()]: pose }); setName(''); }}>{t('modelWorkspace.keepPose')}</button>
    </div>
    {Object.entries(poses).map(([label, values]) => <div className="model-compact-row" key={label}>
      <button type="button" className="model-flex" data-localization-ignore="true" onClick={() => onOptions({ ...options, pose: values })}>{label}</button>
      <ModelToolButton icon={Trash2} label={t('modelWorkspace.deletePose')} onClick={() => { const next = { ...poses }; delete next[label]; setPoses(next); }} />
    </div>)}
    <small>{t('modelWorkspace.poseHelp')}</small>
  </details>;
}
