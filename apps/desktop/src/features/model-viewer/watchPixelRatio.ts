/* SPDX-License-Identifier: GPL-3.0-only */

// Moving a window between displays can change its scale without changing the CSS rectangle.
export function watchPixelRatio(resize: () => void) {
  let ratio = window.devicePixelRatio;
  const resolution = () => window.matchMedia('(resolution: ' + ratio + 'dppx)');
  let query = resolution();
  const changed = () => {
    if (window.devicePixelRatio === ratio) return;
    ratio = window.devicePixelRatio;
    query.removeEventListener('change', changed);
    query = resolution();
    query.addEventListener('change', changed);
    resize();
  };
  query.addEventListener('change', changed);
  // Chromium can change the ratio without firing resize or media query events.
  // Check just the ratio, without reading layout, while the preview is mounted.
  const timer = window.setInterval(changed, 400);
  return () => {
    window.clearInterval(timer);
    query.removeEventListener('change', changed);
  };
}
