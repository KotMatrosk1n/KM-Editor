/* SPDX-License-Identifier: GPL-3.0-only */

export function formatByteSize(value: number, formatLocale: string) {
  const absoluteValue = Math.max(0, value);
  if (absoluteValue < 1024) {
    return `${absoluteValue.toLocaleString(formatLocale)} B`;
  }

  const units = ['KB', 'MB', 'GB', 'TB'] as const;
  let size = absoluteValue / 1024;
  let unitIndex = 0;
  while (size >= 1024 && unitIndex < units.length - 1) {
    size /= 1024;
    unitIndex += 1;
  }

  const maximumFractionDigits = size >= 10 || unitIndex === 0 ? 0 : 1;
  return `${size.toLocaleString(formatLocale, { maximumFractionDigits })} ${units[unitIndex]}`;
}
