/* SPDX-License-Identifier: GPL-3.0-only */

import { useState } from 'react';
import { ArrowDown, ArrowUp, BadgeCheck, Gamepad2 } from 'lucide-react';
import { useLocalization } from '../../localization';

// Illustrative values in clockwise order starting at HP. No save data is loaded.
const views = ['stats', 'evs', 'ivs'] as const;
type View = typeof views[number];
const example = {
  stats: { values: [326, 182, 249, 197, 235, 212], max: 400 },
  evs: { values: [164, 16, 80, 80, 48, 120], max: 252 },
  ivs: { values: [15, 9, 24, 12, 18, 11], max: 31 }
};
const stats = ['hp', 'attack', 'defense', 'speed', 'spDef', 'spAtk'] as const;
function point(index: number, radius: number) {
  const angle = index * Math.PI / 3;
  return { x: Math.sin(angle) * radius, y: -Math.cos(angle) * radius };
}
function vertices(points: { x: number; y: number }[]) {
  return points.map(({ x, y }) => x + ',' + y).join(' ');
}

function SummaryExample({ view }: { view: View }) {
  const { t, translateLiteral } = useLocalization();
  const labels = {
    hp: t('summaryStats.zaHp'), attack: translateLiteral('Attack'), defense: translateLiteral('Defense'),
    speed: translateLiteral('Speed'), spDef: t('summaryStats.zaSpDef'), spAtk: t('summaryStats.zaSpAtk')
  };
  const { values, max } = example[view];
  const points = values.map((value, i) => point(i, 96 * value / max));
  return <div aria-live="polite" aria-atomic="true">
    <div className="za-summary-plot">
      <svg viewBox="-100 -100 200 200" aria-hidden="true">
        {[24, 48, 72, 96].map(r => <polygon key={r} points={vertices(stats.map((_, i) => point(i, r)))} />)}
        {stats.map((stat, i) => <line key={stat} x2={point(i, 96).x} y2={point(i, 96).y} />)}
        <polygon className="za-summary-polygon" points={vertices(points)} />
        {points.map(({ x, y }, i) => <circle key={stats[i]} cx={x} cy={y} r="3.5" />)}
      </svg>
      <dl className="za-summary-chart">
        {stats.map((stat, i) => <div key={stat}><dt>{labels[stat]}</dt><dd>{values[i]}</dd></div>)}
      </dl>
    </div>
    <p className="za-summary-caption">
      {view === 'ivs' && <strong>{t('summaryStats.zaGrade')}</strong>}
      {t(`summaryStats.mode.${view}.help`)}
    </p>
  </div>;
}

type Props = { enabled: boolean; disabled: boolean; onChange: (enabled: boolean) => void };

export function ZaSummaryViews({ enabled, disabled, onChange }: Props) {
  const { t } = useLocalization();
  const [view, setView] = useState<View>('evs');
  return <div className="za-summary-body">
    <div className="za-summary-config">
      <label className="za-summary-toggle">
        {t('summaryStats.zaEnable')}
        <input type="checkbox" role="switch" checked={enabled} disabled={disabled}
          onChange={event => onChange(event.target.checked)} />
      </label>
      <p>{t('summaryStats.zaWhere')}</p>
      <h3><Gamepad2 size={19} aria-hidden="true" />{t('summaryStats.zaStick')}</h3>
      <div className="za-summary-directions">
        <span><ArrowDown size={17} aria-hidden="true" />{t('summaryStats.zaNext')}</span>
        <span><ArrowUp size={17} aria-hidden="true" />{t('summaryStats.zaPrevious')}</span>
      </div>
      <p>{t('summaryStats.zaCenter')}</p>
      <p className="za-summary-judge"><BadgeCheck size={18} aria-hidden="true" />{t('summaryStats.zaJudge')}</p>
    </div>
    <section className="za-summary-preview" aria-labelledby="za-summary-preview-title">
      <div className="za-summary-header">
        <h3 id="za-summary-preview-title">{t('summaryStats.zaExample')}</h3>
        <div role="group" aria-label={t('summaryStats.cycle')} className="za-summary-tabs">
          {views.map(mode => <button type="button" key={mode} aria-pressed={mode === view} onClick={() => setView(mode)}>
            {mode === 'ivs' ? t('summaryStats.zaIvs') : t(`summaryStats.mode.${mode}`)}
          </button>)}
        </div>
      </div>
      <SummaryExample view={view} />
    </section>
  </div>;
}
