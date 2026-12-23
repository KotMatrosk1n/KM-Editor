/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useRef, type ComponentPropsWithoutRef } from 'react';

type Props = Pick<ComponentPropsWithoutRef<'input'>, 'aria-label' | 'disabled' | 'title'> & {
  value: number | null;
  min?: number;
  max?: number;
  step?: number;
  integer?: boolean;
  onChange: (value: number) => void;
  inputRef?: (node: HTMLInputElement | null) => void;
};

// Let the browser retain partial input. Only preview valid values, then restore
// the latest accepted value on blur, including updates from undo or selection.
export function NumberDraftInput({
  value, min, max, step = 1, integer = false, onChange, inputRef, disabled, ...attributes
}: Props) {
  const input = useRef<HTMLInputElement | null>(null);
  const display = value === null ? '' : String(+value.toFixed(6));
  useEffect(() => {
    if (input.current && document.activeElement !== input.current) input.current.value = display;
  }, [display]);
  return <input {...attributes} type="number" min={min} max={max} step={step} disabled={disabled} defaultValue={display}
    ref={node => { input.current = node; inputRef?.(node); }}
    onBlur={event => { event.target.value = display; }}
    onChange={event => {
      const next = event.target.valueAsNumber;
      if (!Number.isFinite(next) || (integer && !Number.isInteger(next))) return;
      if ((min !== undefined && next < min) || (max !== undefined && next > max)) return;
      onChange(next);
    }} />;
}
