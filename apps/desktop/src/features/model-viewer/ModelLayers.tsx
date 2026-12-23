/* SPDX-License-Identifier: GPL-3.0-only */
import { ArrowUp, ArrowDown, Copy, Eye, EyeOff, Trash2 } from 'lucide-react';
import { useLocalization } from '../../localization';
import { NumberDraftInput } from '../../components/NumberDraftInput';
import { ModelToolButton } from './ModelToolButton';
import type { TextureRule } from './modelTextureBridge';

export function ModelLayers({ layers, disabled, onChange }: {
  layers: TextureRule[]; disabled: boolean; onChange: (layers: TextureRule[], action: string) => void;
}) {
  const { t } = useLocalization();
  return <fieldset className="model-layers" disabled={disabled}>
    {layers.map((layer, i) => {
      const patch = (values: Partial<TextureRule>) => onChange(layers.map((item, index) => index === i ? { ...item, ...values } : item), i + Object.keys(values)[0]);
      const move = (to: number) => {
        const next = layers.slice();
        next.splice(i, 1);
        next.splice(to, 0, layer);
        onChange(next, 'move');
      };
      const title = layer.name || (layer.image ? 'PNG' : layer.from + ' → ' + layer.to);
      return <div className="model-layer" key={i}>
        <div className="model-compact-row">
          <ModelToolButton icon={layer.enabled === false ? EyeOff : Eye} label={t('modelWorkspace.visibleLayer')} aria-pressed={layer.enabled !== false} onClick={() => patch({ enabled: layer.enabled === false })} />
          <input type="text" className="model-flex" aria-label={t('modelWorkspace.layerName')} placeholder={title} title={title} maxLength={80} value={layer.name ?? ''} onChange={e => patch({ name: e.target.value })} />
          <ModelToolButton icon={ArrowUp} label={t('modelWorkspace.moveUp')} disabled={i === layers.length - 1} onClick={() => move(i+1)} />
          <ModelToolButton icon={ArrowDown} label={t('modelWorkspace.moveDown')} disabled={!i} onClick={() => move(i-1)} />
          <ModelToolButton icon={Copy} label={t('modelWorkspace.duplicate')} disabled={!!layer.image || layers.length >= 32} onClick={() => onChange([...layers.slice(0,i+1), { ...layer }, ...layers.slice(i+1)], 'duplicate')} />
          <ModelToolButton icon={Trash2} label={t('modelWorkspace.deleteLayer')} onClick={() => onChange(layers.filter((_, j) => i !== j), 'delete')} />
        </div>
        <div className="model-compact-row">
          {layer.image ? <small>PNG</small> : <>
            <input type="color" aria-label={t('modelViewer.texture.from')} value={layer.from} onChange={e => patch({ from: e.target.value })} />
            <input type="color" aria-label={t('modelViewer.texture.to')} value={layer.to} onChange={e => patch({ to: e.target.value })} />
            <NumberDraftInput integer min={0} max={100} aria-label={t('modelViewer.texture.tolerance', { value: layer.tolerance })} title={t('modelViewer.texture.tolerance', { value: layer.tolerance })}
              value={layer.tolerance} onChange={tolerance => patch({ tolerance })} />
            {layer.seed != null && <small title={t('modelWorkspace.connected')}>◎</small>}
          </>}
          <input type="range" className="model-flex" aria-label={t('modelWorkspace.opacity')} title={t('modelWorkspace.opacity')} min={0} max={100} value={layer.opacity ?? 100} onChange={e => patch({ opacity: Number(e.target.value) })} />
          <small>{layer.opacity ?? 100}%</small>
        </div>
      </div>;
    }).reverse()}
  </fieldset>;
}
