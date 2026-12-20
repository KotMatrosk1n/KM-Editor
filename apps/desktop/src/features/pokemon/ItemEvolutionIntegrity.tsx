/* SPDX-License-Identifier: GPL-3.0-only */

import { useEffect, useState } from 'react';
import { ArrowRight, RefreshCw } from 'lucide-react';
import type { CheckPokemonIntegrityResponse, EditSession, ProjectPaths } from '../../bridge/contracts';
import type { ProjectBridge } from '../../bridge/projectBridge';
import { usePublishCommonEditorDiagnostics } from '../../components/CommonEditorDiagnostics';
import { formatDiagnosticSummary } from '../../diagnostics';
import { useLocalization } from '../../localization';
import './ItemEvolutionIntegrity.css';

export const itemEvolutionField = 'itemEvolutionLevels';

type Props = {
  check: ProjectBridge['checkPokemonIntegrity'];
  paths: ProjectPaths;
  session: EditSession | null;
  canStage: boolean;
  onStage: () => Promise<boolean>;
  sourceName: (personalId: number) => string;
  targetName: (species: number, form: number) => string;
};

export function ItemEvolutionIntegrity({ check, paths, session, canStage, onStage, sourceName, targetName }: Props) {
  const { t, translateLiteral } = useLocalization();
  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState<CheckPokemonIntegrityResponse | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    let current = true;
    setResult(null);
    setFailed(false);
    void check({ paths, session }).then(
      value => { if (current) setResult(value); },
      () => { if (current) setFailed(true); }
    );
    return () => { current = false; };
  }, [check, paths, session, revision]);

  const diagnostic = result?.diagnostics.find(item => item.severity === 'error');
  usePublishCommonEditorDiagnostics(result?.diagnostics ?? []);
  const checking = !failed && !result;
  const state = failed ? 'Blocked' : result?.state;
  const refresh = () => setRevision(previous => previous + 1);
  return <div className="pokemon-detail-panel pokemon-item-integrity" aria-busy={checking}>
    <div className="pokemon-detail-heading">
      <h4>{t('pokemon.itemLevels.title')}</h4>
      <div className="item-integrity-actions">
        <strong role="status" data-state={state}>
          {state ? t('restoration.integrityState.' + state) : t('outputSafety.status.checking')}
        </strong>
        {state === 'Available' ? <button className="primary-button compact-button" type="button"
          disabled={!canStage} onClick={async () => { if (!await onStage()) refresh(); }}>
          {t('pokemon.itemLevels.stage')}
        </button> : null}
        <button className="secondary-button compact-button" type="button" disabled={checking}
          onClick={refresh} aria-label={t('gameplaySettings.refresh')} title={t('gameplaySettings.refresh')}>
          <RefreshCw aria-hidden="true" size={15} />
        </button>
      </div>
    </div>
    <p className="field-note">{t('pokemon.itemLevels.help')}</p>
    {failed || result?.detail ? <p role="alert">{diagnostic ? formatDiagnosticSummary(diagnostic, translateLiteral, t) : result?.detail || t('pokemon.itemLevels.failed')}</p> : null}
    {result ? <>
      <div className="item-integrity-count">{t('pokemon.itemLevels.count')} <strong>{result.rows.length}</strong></div>
      <ul className="item-integrity-rows">
        {result.rows.map(({ personalId, evolution }) => (
          <li key={personalId + ':' + evolution.slot}>
            <span className="item-integrity-branch" data-localization-ignore="true">
              <strong>{sourceName(personalId)}</strong>
              <ArrowRight size={14} aria-hidden="true" />
              <span>{targetName(evolution.species, evolution.form)}</span>
            </span>
            <span>{translateLiteral(evolution.methodName)}</span>
            <span data-localization-ignore="true">{evolution.argumentValue || evolution.argument}</span>
            {evolution.level > 0 ? <strong>{t('pokemon.evolutionLevelSummary', { level: evolution.level })}</strong>
              : <span>{t('pokemon.itemLevels.unrestricted')}</span>}
          </li>
        ))}
      </ul>
    </> : null}
  </div>;
}
