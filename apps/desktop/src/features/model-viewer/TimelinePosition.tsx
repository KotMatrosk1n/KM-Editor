/* SPDX-License-Identifier: GPL-3.0-only */
import type { CSSProperties, ReactNode } from 'react';

/** Supply frame coordinates and the optional particle swatch to the timeline styles. */
export function TimelinePosition({ left, top, width, color, children }: {
  left: string;
  top?: number;
  width?: string;
  color?: string;
  children: ReactNode;
}) {
  return <span className="model-timing" style={{
    '--frame-left': left,
    '--frame-top': top === undefined ? undefined : top + 'px',
    '--frame-width': width,
    '--particle-color': color
  } as CSSProperties}>{children}</span>;
}
