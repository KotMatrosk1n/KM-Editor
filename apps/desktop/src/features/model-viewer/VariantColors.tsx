/* SPDX-License-Identifier: GPL-3.0-only */
import { useMemo, useState } from 'react';
import type { ProjectPaths } from '../../bridge/contracts';
import { useLocalization } from '../../localization';
import { loadModelTextures, loadTextureImage, type ModelTexture, type TextureChange } from './modelTextureBridge';
import { pixels } from './meshExchange';
import { Painting } from './meshPaint';
import { adjust, collectPaintChanges } from './surfacePaint';

export type Variant = { id: string; form: number; gender: number; shiny: boolean; formLabel?: string | null };
type Target = { image: ModelTexture; members: Variant[] };

// A single image may be used by multiple forms. Never apply an adjustment twice.
export function colorTargets(material: string, variants: [Variant, ModelTexture[]][]) {
  const groups = new Map<string, Target>();
  for (const [variant, images] of variants) {
    const matches = images.filter(a => a.editable && a.materials.includes(material)
      && /_(alb|col|lyc|albedo|diffuse)(?:[._]|$)/i.test(a.id));
    if (matches.length !== 1) continue;
    const image = matches[0];
    const group = groups.get(image.id) ?? { image, members: [] };
    if (image.sourceHash !== group.image.sourceHash) throw Error('source');
    group.members.push(variant);
    groups.set(image.id, group);
  }
  return [...groups.values()];
}

function Swatch({ image, hsl }: { image: ModelTexture; hsl: number[] }) {
  const preview = useMemo(() => {
    const thumb = pixels(image.thumbnailWidth, image.thumbnailHeight, image.pixels);
    return adjust(thumb, hsl[0], hsl[1], hsl[2]).toDataURL();
  }, [image, hsl]);
  return <img width={48} height={48} alt="" src={preview} />;
}

export function VariantColors({ paths, variants, material, hsl, run, stage }: {
  paths: ProjectPaths; variants: Variant[]; material: string; hsl: number[];
  run: (fn: () => Promise<void>) => Promise<void>; stage: (batch: TextureChange[]) => Promise<void>;
}) {
  const { t } = useLocalization();
  const [targets, setTargets] = useState<Target[]>();
  const [checked, setChecked] = useState<string[]>([]);
  const describe = (v: Variant) => [v.formLabel, t('modelViewer.variant', { form: v.form, gender: v.gender }),
    v.shiny && t('modelViewer.shiny')].filter(Boolean).join(' · ');
  async function scan() {
    const all: [Variant, ModelTexture[]][] = [];
    for (const variant of variants) {
      const images = await loadModelTextures(paths, variant.id);
      all.push([variant, images.filter(i => i.materials.includes(material))]);
    }
    setTargets(colorTargets(material, all));
    setChecked([]);
  }
  async function apply() {
    const batch: TextureChange[] = [];
    let budget = 16777216;
    for (const { image, members } of targets ?? []) {
      if (!checked.includes(image.id)) continue;
      budget -= image.width * image.height;
      if (budget < 0) throw Error('size');
      const id = members[0].id;
      const raw = await loadTextureImage(paths, id, image, []);
      if (raw.sourceHash !== image.sourceHash) throw Error('source');
      const canvas = Painting.fromPixels(image, raw.pixels, pixels(1, 1));
      canvas.layers[canvas.index] = adjust(canvas.image, hsl[0], hsl[1], hsl[2]);
      canvas.render();
      const [change] = await collectPaintChanges([canvas]);
      batch.push({ ...change, targetModel: id });
    }
    if (batch.length !== checked.length) throw Error('target');
    await stage(batch);
    setChecked([]);
    setTargets(undefined);
  }
  return <details><summary>{t('mesh.variants')} · HSL</summary>
    <small>{t('mesh.variantHelp')}</small>
    <button type="button" onClick={() => void run(scan)}>{t('mesh.variants')}</button>
    {targets && <small>{targets.reduce((n, row) => n + row.members.length, 0)} / {variants.length}</small>}
    {targets?.map(({ image, members }) => <label key={image.id} title={image.id}>
      <input type="checkbox" checked={checked.includes(image.id)} onChange={e => setChecked(e.target.checked
        ? [...checked, image.id] : checked.filter(i => i !== image.id))} />
      <Swatch image={image} hsl={hsl} />
      <span>{members.map(describe).join(' / ')}</span>
    </label>)}
    {!!checked.length && <button type="button" disabled={!hsl.some(Boolean)}
      onClick={() => void run(apply)}>{t('mesh.stagePaint')} · {checked.length}</button>}
  </details>;
}
