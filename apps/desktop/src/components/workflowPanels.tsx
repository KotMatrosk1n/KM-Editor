/* SPDX-License-Identifier: GPL-3.0-only */

import { Activity, AlertCircle, AlertTriangle, CheckCircle, ChevronDown, ClipboardCheck } from 'lucide-react';
import { type ReactNode, useId, useMemo, useState } from 'react';
import { type ApiDiagnostic, type ApplyResult, type ChangePlan } from '../bridge/contracts';
import { formatDiagnosticSummary, isProjectSetupConfirmation } from '../diagnostics';
import { useDiagnosticNavigation } from '../diagnosticActions';
import { useLocalization } from '../localization';
import {
  DiagnosticTechnicalDetails,
  OccurrenceCount,
} from '../features/workbench/AnalysisPresentation';
import {
  diagnosticTechnicalIdentity,
  diagnosticSeverityPriority,
  groupDiagnosticsForPresentation,
  presentationDiagnosticMessage,
  presentationDiagnosticSeverity
} from '../features/workbench/analysisPresentationUtils';
import { ChangeList } from '../features/changes/ChangeList';
import { ContextHelp } from './ContextHelp';
import {
  useCommonEditorDiagnostics,
  usePublishCommonEditorDiagnostics
} from './CommonEditorDiagnostics';
import { mergeEditorDiagnostics } from './commonEditorDiagnosticsState';
import { ReportableDiagnosticIssuesLink } from './ReportableErrorScreen';
import { BugReportActions } from './BugReportActions';
import { hasAppliedOutputChanges } from '../applyResultDiagnostics';

export type WorkflowPanelOutput = {
  actionDiagnostics: ApiDiagnostic[];
  applyResult: ApplyResult | null;
  changePlan: ChangePlan | null;
};

export function Metric({
  help,
  label,
  value,
  valueIsRaw = false
}: {
  help?: ReactNode;
  label: string;
  value: string;
  valueIsRaw?: boolean;
}) {
  const { translateLiteral } = useLocalization();

  return (
    <div className="metric">
      <span className="metric-label">
        <span>{translateLiteral(label)}</span>
        {help ? <ContextHelp label={translateLiteral(label)}>{help}</ContextHelp> : null}
      </span>
      <span
        className="metric-value metric-value-small"
        data-localization-ignore={valueIsRaw ? 'true' : undefined}
      >
        {valueIsRaw ? value : translateLiteral(value)}
      </span>
    </div>
  );
}

export function ApplyResultSection({ applyResult, compact = false }: { applyResult: ApplyResult; compact?: boolean }) {
  const { formatLocale, t, translateLiteral } = useLocalization();
  const outputTransaction = applyResult.outputTransaction;
  const hasErrors =
    applyResult.diagnostics.some((diagnostic) => diagnostic.severity === 'error') ||
    outputTransaction?.outcome === 'recoveryRequired';
  const hasWarnings = applyResult.diagnostics.some(
    (diagnostic) => diagnostic.severity === 'warning'
  ) || outputTransaction?.outcome === 'rolledBack';
  const status = hasErrors
    ? outputTransaction?.outcome === 'recoveryRequired'
      ? t('workflowPanels.outputTransaction.outcome.recoveryRequired')
      : 'Error'
    : hasWarnings
      ? outputTransaction?.outcome === 'rolledBack'
        ? t('workflowPanels.outputTransaction.outcome.rolledBack')
        : 'Warning'
      : hasAppliedOutputChanges(applyResult)
        ? applyResult.writtenFiles.length > 0
          ? 'Written'
          : t('workflowPanels.outputTransaction.outcome.committed')
        : 'No changes';
  const ResultIcon = hasErrors ? AlertCircle : hasWarnings ? AlertTriangle : CheckCircle;

  return (
    <section
      aria-labelledby="apply-result-heading"
      className={`panel wide-panel apply-result-panel ${compact ? 'changes-files ' : ''}apply-result-${hasErrors ? 'error' : hasWarnings ? 'warning' : 'success'}`}
    >
      <div className="panel-heading">
        <ResultIcon aria-hidden="true" size={18} />
        <h2 id="apply-result-heading">{translateLiteral('Apply Result')}</h2>
      </div>

      <div className="change-plan-status">
        <Metric
          help={t('workflowPanels.metric.applyStatusHelp')}
          label="Status"
          value={status}
        />
        <Metric
          help={t('workflowPanels.metric.writtenFilesHelp')}
          label="Written files"
          value={applyResult.writtenFiles.length.toString()}
        />
        {outputTransaction ? (
          <Metric
            label={t('workflowPanels.outputTransaction.label')}
            value={t(`workflowPanels.outputTransaction.outcome.${outputTransaction.outcome}`)}
          />
        ) : null}
      </div>

      {outputTransaction ? (
        <div className={`output-transaction-summary output-transaction-${outputTransaction.outcome}`}>
          <p>
            {t('workflowPanels.outputTransaction.summary', {
              count: outputTransaction.targetCount,
              outcome: t(`workflowPanels.outputTransaction.outcome.${outputTransaction.outcome}`),
              time: new Intl.DateTimeFormat(formatLocale, {
                dateStyle: 'medium',
                timeStyle: 'short'
              }).format(new Date(outputTransaction.completedAtUtc))
            })}
          </p>
          <details>
            <summary>{t('workflowPanels.outputTransaction.details')}</summary>
            <dl>
              <div>
                <dt>{t('workflowPanels.outputTransaction.id')}</dt>
                <dd data-localization-ignore="true">{outputTransaction.transactionId}</dd>
              </div>
              {outputTransaction.outcomeCode ? (
                <div>
                  <dt>{t('workflowPanels.outputTransaction.outcomeCode')}</dt>
                  <dd data-localization-ignore="true">{outputTransaction.outcomeCode}</dd>
                </div>
              ) : null}
            </dl>
          </details>
        </div>
      ) : null}

      {applyResult.writtenFiles.length > 0 ? (
        compact ? (
          <FileDisclosure path={applyResult.writtenFiles.length === 1 ? applyResult.writtenFiles[0] : undefined}
            label={<span>{translateLiteral('Written files')} <b>{applyResult.writtenFiles.length.toLocaleString(formatLocale)}</b></span>}>
            <ChangeList items={applyResult.writtenFiles} searchText={path => path} searchLabel={t('changes.files.search')}>
              {files => <WrittenFiles files={files} />}
            </ChangeList>
          </FileDisclosure>
        ) : <WrittenFiles files={applyResult.writtenFiles} />
      ) : (
        <p className="empty-copy">{translateLiteral('No files were written.')}</p>
      )}
    </section>
  );
}

function WrittenFiles({ files }: { files: readonly string[] }) {
  return (
    <ul className="written-file-list">
      {files.map(path => <li data-localization-ignore="true" key={path}>{path}</li>)}
    </ul>
  );
}

export function WorkflowPanelOutputSections({
  output,
  scrollAfterEntries,
  workflowDiagnostics
}: {
  output: WorkflowPanelOutput;
  scrollAfterEntries?: number;
  workflowDiagnostics: ApiDiagnostic[];
}) {
  const combinedDiagnostics = [
    ...workflowDiagnostics,
    ...output.actionDiagnostics,
    ...(output.changePlan?.diagnostics ?? []),
    ...(output.applyResult?.diagnostics ?? [])
  ];

  return (
    <>
      {output.changePlan ? <ChangePlanSection changePlan={output.changePlan} /> : null}
      {output.applyResult ? <ApplyResultSection applyResult={output.applyResult} /> : null}
      <DiagnosticsSection
        diagnostics={combinedDiagnostics}
        scrollAfterEntries={scrollAfterEntries}
      />
    </>
  );
}

function FileDisclosure({ label, path, children }: { label: ReactNode; path?: string; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  const id = useId();
  return <div className="changes-file-disclosure">
    <button type="button" className="changes-file-toggle" aria-expanded={open} aria-controls={id}
      onClick={() => setOpen(!open)}>
      <ChevronDown aria-hidden="true" size={16} />{label}
      {path && <span className="changes-file-path" data-localization-ignore="true" title={path}>{path}</span>}
    </button>
    <div id={id} hidden={!open}>{open && children}</div>
  </div>;
}

type PlanWrite = ChangePlan['writes'][number];

function outputAction(write: PlanWrite) {
  return write.deletesOutput ? 'delete' : write.replacesExistingOutput ? 'replace' : 'create';
}

function outputState(write: PlanWrite) {
  switch (outputAction(write)) {
    case 'delete': return 'Deletes output file';
    case 'replace': return 'Replaces output file';
    case 'create': return 'Creates output file';
  }
}

function PlanSources({ write }: { write: PlanWrite }) {
  const { translateLiteral } = useLocalization();
  return <div>
    <dt>{translateLiteral('Sources')}</dt>
    <dd data-localization-ignore="true">{write.sources.map(source =>
      `${translateLiteral(formatProjectFileLayer(source.layer))} ${source.relativePath}`).join(', ')}</dd>
  </div>;
}

const actions = ['create', 'replace', 'delete'] as const;

function CompactPlan({ writes }: { writes: PlanWrite[] }) {
  const { t, translateLiteral, formatLocale } = useLocalization();
  const counts = useMemo(() => {
    const totals = { create: 0, replace: 0, delete: 0 };
    for (const write of writes) totals[outputAction(write)]++;
    return totals;
  }, [writes]);
  const summary = actions.map(action => counts[action] > 0 && (
    <span key={action} className={action === 'delete' ? 'is-delete' : undefined}>
      {t(`changes.files.${action}`, { count: counts[action].toLocaleString(formatLocale) })}
    </span>
  ));
  return (
    <FileDisclosure label={summary} path={writes.length === 1 ? writes[0]?.targetRelativePath : undefined}>
      <ChangeList items={writes} searchLabel={t('changes.files.search')}
        searchText={write => [write.targetRelativePath, translateLiteral(outputState(write)), translateLiteral(write.reason),
          ...write.sources.map(source => source.relativePath)].join('\n')}>
        {visible => <ul className="change-plan-list">
          {visible.map(write => (
            <li key={write.targetRelativePath}>
              <details>
                <summary>
                  <ChevronDown aria-hidden="true" size={15} />
                  <strong data-localization-ignore="true">{write.targetRelativePath}</strong>
                  <span className={write.deletesOutput ? 'is-delete' : ''}>{translateLiteral(outputState(write))}</span>
                </summary>
                <div className="change-plan-description">
                  <p>{translateLiteral(write.reason)}</p>
                  <dl><PlanSources write={write} /></dl>
                </div>
              </details>
            </li>
          ))}
        </ul>}
      </ChangeList>
    </FileDisclosure>
  );
}

export function ChangePlanSection({ changePlan, compact = false }: { changePlan: ChangePlan; compact?: boolean }) {
  const { t, translateLiteral } = useLocalization();

  return (
    <section aria-labelledby="change-plan-heading" className={compact ? 'panel wide-panel changes-files' : 'panel wide-panel'}>
      <div className="panel-heading">
        <ClipboardCheck aria-hidden="true" size={18} />
        <h2 id="change-plan-heading">{translateLiteral('Output Plan')}</h2>
        <ContextHelp label={translateLiteral('Output Plan')}>
          {t('workflowPanels.outputPlanHelp')}
        </ContextHelp>
      </div>

      <div className="change-plan-status">
        <Metric
          help={t('workflowPanels.metric.planStatusHelp')}
          label="Plan status"
          value={changePlan.canApply ? 'Ready' : 'Needs fixes'}
        />
        <Metric
          help={t('workflowPanels.metric.targetFilesHelp')}
          label="Target files"
          value={changePlan.writes.length.toString()}
        />
      </div>

      {changePlan.writes.length > 0 ? (
        compact ? <CompactPlan writes={changePlan.writes} /> :
        <ul className="change-plan-list">
          {changePlan.writes.map((write) => (
            <li key={write.targetRelativePath}>
              <div>
                <strong data-localization-ignore="true">{write.targetRelativePath}</strong>
                <span>{translateLiteral(write.reason)}</span>
              </div>
              <dl>
                <div>
                  <dt>{translateLiteral('Output state')}</dt>
                  <dd>{translateLiteral(outputState(write))}</dd>
                </div>
                <PlanSources write={write} />
              </dl>
            </li>
          ))}
        </ul>
      ) : (
        <p className="empty-copy">{translateLiteral('No target files in this plan.')}</p>
      )}
    </section>
  );
}

export function DiagnosticsSection({
  diagnostics,
  scrollAfterEntries
}: {
  diagnostics: ApiDiagnostic[];
  scrollAfterEntries?: number;
}) {
  usePublishCommonEditorDiagnostics(diagnostics);
  // Scrolling is now decided by the single common presentation rather than by
  // whichever editor happened to publish an entry first.
  void scrollAfterEntries;
  return null;
}

function DiagnosticsPanel({
  hideHeading = false,
  diagnostics,
  scrollAfterEntries
}: {
  hideHeading?: boolean;
  diagnostics: ApiDiagnostic[];
  scrollAfterEntries?: number;
}) {
  const { t, translateLiteral } = useLocalization();
  const headingId = useId();
  const diagnosticNavigation = useDiagnosticNavigation();
  const formatMessage = (diagnostic: ApiDiagnostic) => (
    formatDiagnosticSummary(diagnostic, translateLiteral, t)
  );
  const presentedMessage = (diagnostic: ApiDiagnostic) => (
    presentationDiagnosticMessage(diagnostic, diagnostics, formatMessage)
  );
  const presentedSeverity = (diagnostic: ApiDiagnostic) => (
    presentationDiagnosticSeverity(diagnostic, diagnostics, formatMessage)
  );
  const groupedDiagnostics = groupDiagnosticsForPresentation(
    diagnostics,
    (diagnostic) => [presentedSeverity(diagnostic), presentedMessage(diagnostic)],
    diagnosticTechnicalIdentity,
    (diagnostic) => diagnosticSeverityPriority(presentedSeverity(diagnostic))
  );
  const isScrollable = scrollAfterEntries !== undefined &&
    groupedDiagnostics.length > scrollAfterEntries;
  const groups = [
    {
      diagnostics: groupedDiagnostics.filter(
        ({ diagnostics: identities }) => presentedSeverity(identities[0]!.diagnostic) === 'error'
      ),
      label: 'Error',
      severity: 'error' as const
    },
    {
      diagnostics: groupedDiagnostics.filter(
        ({ diagnostics: identities }) => presentedSeverity(identities[0]!.diagnostic) === 'warning'
      ),
      label: 'Warnings',
      severity: 'warning' as const
    },
    {
      diagnostics: groupedDiagnostics.filter(
        ({ diagnostics: identities }) => presentedSeverity(identities[0]!.diagnostic) === 'info'
      ),
      label: 'Information',
      severity: 'info' as const
    }
  ].filter((group) => group.diagnostics.length > 0);

  if (groups.length === 0) {
    return null;
  }
  const primaryAction = [...diagnostics]
    .sort((left, right) => (
      diagnosticSeverityPriority(right.severity) - diagnosticSeverityPriority(left.severity)
    ))
    .map((diagnostic) => diagnosticNavigation.resolveAction(diagnostic))
    .find((action) => action !== null);

  return (
    <section aria-label={hideHeading ? translateLiteral('Diagnostics') : undefined}
      aria-labelledby={hideHeading ? undefined : headingId} className={hideHeading ? 'project-setup-diagnostic-content' : 'panel wide-panel'}>
      <div className="panel-heading">
        {!hideHeading ? <>
          <Activity aria-hidden="true" size={18} />
          <h2 id={headingId}>{translateLiteral('Diagnostics')}</h2>
        </> : null}
        <ContextHelp label={translateLiteral('Diagnostics')}>
          {t('workflowPanels.diagnosticsHelp')}
        </ContextHelp>
        {primaryAction ? (
          <button
            className="diagnostic-open-action secondary-button"
            onClick={() => diagnosticNavigation.navigate(primaryAction.location)}
            type="button"
          >
            {t('diagnostics.openAction', {
              target: translateLiteral(primaryAction.targetLabel)
            })}
          </button>
        ) : null}
      </div>

      <div className={`diagnostic-groups ${isScrollable ? 'diagnostic-list-scrollable' : ''}`}>
        {groups.map((group) => (
          <details
            className={`diagnostic-group diagnostic-group-${group.severity}`}
            key={group.severity}
            open={group.severity !== 'info' || groups.length === 1}
          >
            <summary>
              <span>{translateLiteral(group.label)}</span>
              <span className="diagnostic-count">
                {group.diagnostics.reduce((total, entry) => total + entry.count, 0)}
              </span>
            </summary>
            <ul className="diagnostic-list">
              {group.diagnostics.map(({ count, diagnostics: identities, key }) => {
                const diagnostic = identities[0]!.diagnostic;
                const severity = presentedSeverity(diagnostic);
                return (
                <li
                  className={`diagnostic diagnostic-${severity}`}
                  key={key}
                >
                  <strong>
                    {translateLiteral(formatDiagnosticSeverity(severity))}
                  </strong>
                  <div className="km-analysis-diagnostic-copy">
                     {presentedMessage(diagnostic)}
                     <OccurrenceCount count={count} />
                     <ReportableDiagnosticIssuesLink
                       messages={identities.map((identity) => identity.diagnostic.message)}
                     />
                     {severity === 'error' ? (
                       <BugReportActions codes={identities.map((identity) => identity.diagnostic.code)} />
                     ) : null}
                     <DiagnosticTechnicalDetails
                      diagnostics={identities}
                      summary={translateLiteral('Technical details')}
                    />
                  </div>
                </li>
                );
              })}
            </ul>
          </details>
        ))}
      </div>
    </section>
  );
}

/**
 * Single presentation for diagnostics published by active editor surfaces plus
 * diagnostics owned by the app shell itself.
 */
export function CommonBottomDiagnosticsSection({
  compact = false,
  diagnostics,
  showProjectSetupConfirmations = false
}: {
  compact?: boolean;
  diagnostics: ApiDiagnostic[];
  showProjectSetupConfirmations?: boolean;
}) {
  const { translateLiteral } = useLocalization();
  const publishedDiagnostics = useCommonEditorDiagnostics();
  const combinedDiagnostics = useMemo(
    () => mergeEditorDiagnostics(diagnostics, publishedDiagnostics)
      .filter(diagnostic => showProjectSetupConfirmations || !isProjectSetupConfirmation(diagnostic)),
    [diagnostics, publishedDiagnostics, showProjectSetupConfirmations]
  );

  if (compact) {
    const hasError = combinedDiagnostics.some((diagnostic) => diagnostic.severity === 'error');
    const DiagnosticIcon = hasError ? AlertCircle : Activity;
    return (
      <details className="project-setup-disclosure project-setup-diagnostics">
        <summary>
          <DiagnosticIcon aria-hidden="true" size={16} />
          <strong>{translateLiteral('Diagnostics')}</strong>
          <span>{combinedDiagnostics.length || translateLiteral('No diagnostics.')}</span>
          <ChevronDown aria-hidden="true" size={16} />
        </summary>
        {combinedDiagnostics.length > 0 ? <DiagnosticsPanel diagnostics={combinedDiagnostics} hideHeading /> : null}
      </details>
    );
  }

  return combinedDiagnostics.length > 0 ? (
    <DiagnosticsPanel
      diagnostics={combinedDiagnostics}
    />
  ) : null;
}

function formatProjectFileLayer(layer: ChangePlan['writes'][number]['sources'][number]['layer']) {
  return {
    base: 'Base',
    generated: 'Generated',
    layered: 'LayeredFS',
    pending: 'Pending'
  }[layer];
}

function formatDiagnosticSeverity(severity: ApiDiagnostic['severity']) {
  switch (severity) {
    case 'error':
      return 'Error';
    case 'warning':
      return 'Warning';
    case 'info':
      return 'Info';
  }
}
