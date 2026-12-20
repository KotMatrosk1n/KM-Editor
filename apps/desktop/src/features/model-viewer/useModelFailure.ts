/* SPDX-License-Identifier: GPL-3.0-only */

import { usePublishCommonEditorDiagnostics } from '../../components/CommonEditorDiagnostics';

export function useModelFailure(code: string | null, message: string) {
  usePublishCommonEditorDiagnostics(code
    ? [{ code, domain: 'workflow.modelTextures', severity: 'error', message }]
    : []);
}

export function cancelled(cause: unknown) {
  return cause instanceof Error && cause.name === 'AbortError';
}
