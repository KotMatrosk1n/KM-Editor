/* SPDX-License-Identifier: GPL-3.0-only */
import type { LucideIcon } from 'lucide-react';
import type { ComponentPropsWithRef } from 'react';

type ToolProps = { icon: LucideIcon; label: string };

export function ModelToolButton({ icon: Icon, label, showLabel, title, children, ...props }:
  ToolProps & ComponentPropsWithRef<'button'> & { showLabel?: boolean }) {
  return <button type="button" className="model-tool" title={title ?? label} aria-label={label} {...props}>
    <Icon aria-hidden="true" size={16} />
    {showLabel ? <span>{label}</span> : null}
    {children}
  </button>;
}

export function ModelToolCheckbox({ icon: Icon, label, title, ...props }: ToolProps & ComponentPropsWithRef<'input'>) {
  return <label className="model-tool" title={title ?? label}>
    <input type="checkbox" aria-label={label} {...props} />
    <Icon aria-hidden="true" size={16} />
  </label>;
}
