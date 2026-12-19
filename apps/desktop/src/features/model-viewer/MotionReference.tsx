/* SPDX-License-Identifier: GPL-3.0-only */
import { memo, useMemo } from 'react';
import { Quaternion } from 'three';
import { degrees, sample, type Path, type Rig } from './motion';

export type ClipKeys = Rig['clip']['tracks'][number][Path];
export const originalCurveHeight = 76;

export const OriginalKeys = memo(function OriginalKeys({ keys, length, top, zoom }: {
  keys: ClipKeys; length: number; top: number; zoom: number;
}) {
  const marks = useMemo(() => {
    // Keep dense sampled clips legible and avoid a DOM element for each sample.
    const columns = 600 * zoom;
    const positions = new Map<number, number>();
    for (const { frame } of keys) {
      if (frame > length) break;
      const column = Math.round(frame / length * columns);
      if (!positions.has(column)) positions.set(column, frame / length * 100);
    }
    return [...positions.values()].map(x => 'M' + x.toFixed(4) + ',0v4').join(' ');
  }, [keys, length, zoom]);
  return <svg className="motion-original-keys" aria-hidden="true" viewBox="0 0 100 4"
    preserveAspectRatio="none" width="100%" height={4} style={{ top }}>
    <path d={marks} vectorEffect="non-scaling-stroke" />
  </svg>;
});

export const OriginalCurve = memo(function OriginalCurve({ rig, bone, transform, axis, length, label }: {
  rig: Rig; bone?: number; transform: Path; axis: number; length: number; label: string;
}) {
  const line = useMemo(() => {
    const rest = bone === undefined ? undefined : rig.bones[bone];
    if (!rest) return '';
    const keys = rig.clip.tracks.find(track => track.bone === bone)?.[transform] ?? [];
    const rotation = transform === 'rotation';
    const q = new Quaternion();
    const component = (value: number[]) => rotation ? degrees(q.fromArray(value).normalize())[axis] : value[axis];
    const steps = Math.min(length, 600);
    const frames = new Set(Array.from({ length: steps + 1 }, (_, i) => i * length / steps));
    const holds = new Map<number, number[]>();
    for (const [i, key] of keys.entries()) {
      if (key.frame > length) break;
      frames.add(key.frame);
      if (keys[i - 1]?.step) holds.set(key.frame, keys[i - 1].value);
    }

    const points: { frame: number; value: number }[] = [];
    for (const frame of [...frames].sort((a, b) => a - b)) {
      const held = holds.get(frame);
      if (held) points.push({ frame, value: component(held) });
      points.push({ frame, value: component(sample(keys, frame, rotation, rest[transform])) });
    }
    let min = Infinity, max = -Infinity;
    for (const { value } of points) {
      min = Math.min(min, value);
      max = Math.max(max, value);
    }
    const range = max - min;
    return points.map(({ frame, value }, i) => {
      const previous = points[i - 1];
      // Break the line at an Euler angle wrap to avoid a spurious full turn.
      const wraps = rotation && previous && previous.frame !== frame && Math.abs(previous.value - value) > 180;
      const y = range ? originalCurveHeight - 8 - 44 * (value - min) / range : originalCurveHeight - 30;
      return (i === 0 || wraps ? 'M' : 'L') + (frame / length * 100).toFixed(4) + ',' + y.toFixed(3);
    }).join(' ');
  }, [rig, bone, transform, axis, length]);
  if (!line) return null;
  return <>
    <span className="motion-curve-label">{label}</span>
    <svg className="motion-original-curve" aria-hidden="true" viewBox={'0 0 100 ' + originalCurveHeight}
      preserveAspectRatio="none" width="100%" height={originalCurveHeight}>
      <path d={line} vectorEffect="non-scaling-stroke" />
    </svg>
  </>;
});
