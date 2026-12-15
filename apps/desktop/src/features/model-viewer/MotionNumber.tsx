/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useRef } from 'react';

// Keep intermediate input such as a minus sign or trailing decimal while typing.
export function MotionNumber({ value, step, onChange, inputRef }: {
  value: number; step: number; onChange: (value: number) => void; inputRef?: (node: HTMLInputElement | null) => void;
}) {
  const input = useRef<HTMLInputElement | null>(null);
  const display = String(+value.toFixed(6));
  useEffect(() => {
    if (input.current && document.activeElement !== input.current) input.current.value = display;
  }, [display]);
  return <input type="number" min={-1000000} max={1000000} step={step} defaultValue={display}
    ref={node => { input.current = node; inputRef?.(node); }}
    onBlur={event => { event.target.value = display; }}
    onChange={event => {
      const next = event.target.valueAsNumber;
      if (Number.isFinite(next) && Math.abs(next) <= 1000000) onChange(next);
    }} />;
}
