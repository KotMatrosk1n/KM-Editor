/* SPDX-License-Identifier: GPL-3.0-only */
import { invoke } from '@tauri-apps/api/core';
import { z } from 'zod';
import { editSessionSchema, kmCommandNames, type EditSession, type ProjectPaths } from '../../bridge/contracts';
import { sendProjectBridgeRequest } from '../../bridge/projectBridgeRequest';

const hex = z.string().regex(/^#[0-9a-f]{6}$/i);
export const textureRuleSchema = z.object({ from: hex, to: hex, tolerance: z.number().int().min(0).max(100),
  opacity: z.number().int().min(0).max(100).optional(), enabled: z.boolean().optional(),
  name: z.string().max(80).nullish().transform(v=>v??undefined).optional(), seed: z.number().int().nonnegative().nullish().transform(v=>v??undefined).optional(), image: z.string().max(23_000_000).nullish().transform(v=>v??undefined).optional() });
export type TextureRule = z.infer<typeof textureRuleSchema>;
export type TextureChange = { targetModel?: string; texture: string; sourceHash: string; changes: TextureRule[] };
export type MaterialChange = { key: string; values: number[]; text?: string | null };
export type AssetChange = { targetModel?: string; asset: string; sourceHash: string; changes: MaterialChange[]; restore?: boolean; motion?: string; geometry?: string; structure?: string };
const materialFieldSchema = z.object({
  key: z.string(), material: z.string(), group: z.string(), name: z.string(), kind: z.string(),
  values: z.array(z.number()).max(4), text: z.string().nullable(), options: z.array(z.string()).max(256), editable: z.boolean(), previewed: z.boolean()
});
const modelAssetSchema = z.object({ id: z.string(), size: z.number(), sourceHash: z.string(), archive: z.string().nullable() });
const resourceSchema = z.object({
  id: z.string(), bones: z.array(z.string()), actions: z.array(z.string()), clipHashes: z.array(z.string().nullable()).nullish(), frames: z.number().int(),
  programs: z.array(z.object({ material:z.string(), shader:z.string(), switches:z.record(z.string(), z.boolean()) })),
  events: z.array(z.object({ name:z.string(), detail:z.string(), start:z.number().int(), end:z.number().int(),
    parameters:z.array(z.object({ key:z.string(), value:z.string(), kind:z.number().int() })).optional() }))
});
export type ModelResource = z.infer<typeof resourceSchema>;
export const modelPropertiesSchema = z.object({
  structures: z.array(resourceSchema).max(2048).optional(),
  assets: z.array(modelAssetSchema).max(2048),
  vanillaAssets: z.array(modelAssetSchema).max(2048).optional(),
  materials: z.array(z.object({ id: z.string(), sourceHash: z.string(), fields: z.array(materialFieldSchema).max(16384) })).max(256)
});
export type ModelProperties = z.infer<typeof modelPropertiesSchema>;
export type MaterialField = z.infer<typeof materialFieldSchema>;
const textureSampleSchema = z.object({
  thumbnailWidth: z.number().int().min(1).max(256), thumbnailHeight: z.number().int().min(1).max(256),
  pixels: z.string().max(350000), colors: z.array(hex).max(16)
});
export const modelTexturesSchema = z.array(z.object({
  editable: z.boolean().default(true),
  id: z.string().max(1024), materials: z.array(z.string()).max(256), sourceHash: z.string().regex(/^[0-9a-f]{64}$/i),
  width: z.number().int().min(1).max(4096), height: z.number().int().min(1).max(4096), mipCount: z.number().int().min(1).max(32), format: z.string(),
  ...textureSampleSchema.shape
})).max(128);
export type ModelTexture = z.infer<typeof modelTexturesSchema>[number];
const transport = (requestJson: string) => invoke<string>('project_bridge', { requestJson });
export function loadModelTextures(paths: ProjectPaths, id: string) {
  return sendProjectBridgeRequest(transport, kmCommandNames.modelTextures, { paths, id }, modelTexturesSchema);
}
export function loadTextureSample(paths: ProjectPaths, id: string, texture: ModelTexture, changes: TextureRule[]) {
  return sendProjectBridgeRequest(transport, kmCommandNames.modelTextures,
    { paths, id, texture: texture.id, sourceHash: texture.sourceHash, changes, thumbnailOnly: true }, textureSampleSchema);
}
export function loadTextureImage(paths: ProjectPaths, id: string, texture: ModelTexture, changes: TextureRule[]) {
  return sendProjectBridgeRequest(transport, kmCommandNames.modelTextures,
    { paths, id, texture: texture.id, sourceHash: texture.sourceHash, changes },
    z.object({ width: z.number().int().min(1).max(4096), height: z.number().int().min(1).max(4096), sourceHash: z.string(), pixels: z.string().max(90_000_000) }));
}
export function loadModelProperties(paths: ProjectPaths, id: string) {
  return sendProjectBridgeRequest(transport, kmCommandNames.modelProperties, { paths, id }, modelPropertiesSchema);
}
export async function stageModelAsset(paths: ProjectPaths, id: string, changes: AssetChange | AssetChange[] | null, session: EditSession | null, restoreVanilla = false, textures:TextureChange[] = []) {
  for (let change of Array.isArray(changes) ? changes : [changes]) {
    const target = change?.targetModel ?? id;
    const prior = change && session?.pendingEdits.find(e => e.domain === 'workflow.modelTextures' && e.recordId === change?.asset);
    if (change?.targetModel) {
      if (prior) throw Error('pending');
      const { targetModel: _, ...payload } = change;
      change = payload;
    }
    if (change && !change.restore && prior?.newValue) {
      const saved = JSON.parse(prior.newValue);
      if (saved.Model !== target || saved.SourceHash !== change.sourceHash) throw Error('pending');
      if (saved.Structure && change.structure === undefined) change = { ...change, structure:saved.Structure };
    }
    const result = await sendProjectBridgeRequest(transport, kmCommandNames.modelAssetStage,
      { paths, id:target, change, session, restoreVanilla }, z.object({ session: editSessionSchema }));
    session = result.session;
  }
  return textures.length ? stageModelTexture(paths,id,textures,session) : { session };
}
export function stagedAssetChanges(session: EditSession | null, model: string): AssetChange[] {
  return (session?.pendingEdits ?? []).flatMap(edit => {
    if (edit.domain !== 'workflow.modelTextures') return [];
    try {
      const value = z.object({
        Model: z.string().max(1024), Kind: z.enum(['material', 'restore', 'geometry', 'structure']), Structure:z.string().nullish(), Geometry: z.string().nullish(), Texture: z.string().max(1024),
        SourceHash: z.string().regex(/^[0-9a-f]{64}$/i),
        MaterialChanges: z.array(z.object({ Key: z.string().max(128), Values: z.array(z.number()).max(4), Text: z.string().max(4096).nullish() })).max(512).nullish()
      }).parse(JSON.parse(edit.newValue ?? ''));
      if (value.Model !== model || value.Texture !== edit.recordId) return [];
      return [{ asset: value.Texture, sourceHash: value.SourceHash, restore: value.Kind === 'restore', geometry: value.Geometry ?? undefined, structure:value.Structure ?? undefined,
        changes: (value.MaterialChanges ?? []).map(c => ({ key: c.Key, values: c.Values, text: c.Text })) }];
    } catch { return []; }
  });
}
export async function stageModelTexture(paths: ProjectPaths, id: string, changes: TextureChange | TextureChange[], session: EditSession | null) {
  // Build a single candidate session. A rejected map leaves the caller's session untouched.
  for (const { targetModel, ...change } of Array.isArray(changes) ? changes : [changes]) {
    if (targetModel && session?.pendingEdits.some(e => e.domain === 'workflow.modelTextures' && e.recordId === change.texture))
      throw Error('pending');
    const result = await sendProjectBridgeRequest(transport, kmCommandNames.modelTextureStage,
      { paths, id: targetModel ?? id, change, session }, z.object({ session: editSessionSchema }));
    session = result.session;
  }
  return { session };
}
export function stagedTextureChanges(session: EditSession | null, ids: string[]): TextureChange[] {
  return (session?.pendingEdits ?? []).flatMap(edit => {
    if (edit.domain !== 'workflow.modelTextures' || !edit.recordId || !ids.includes(edit.recordId)) return [];
    try {
      const value = JSON.parse(edit.newValue ?? '');
      if (value.Kind && value.Kind !== 'texture') return [];
      const changes = z.array(textureRuleSchema).max(32).parse(value.Changes.map((rule: Record<string, unknown>) => ({
        from: rule.From, to: rule.To, tolerance: rule.Tolerance, opacity: rule.Opacity ?? undefined,
        enabled: rule.Enabled ?? undefined, name: rule.Name ?? undefined, seed: rule.Seed ?? undefined, image: rule.Image ?? undefined
      })));
      return [{ texture: edit.recordId, sourceHash: z.string().regex(/^[0-9a-f]{64}$/i).parse(value.SourceHash),
        changes }];
    } catch { return []; }
  });
}

export async function importTexturePng(texture: ModelTexture, file: File): Promise<TextureRule> {
  if (!texture.editable || file.size > 24 * 1024 * 1024) throw Error('texture');
  const data = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = reject;
    reader.onload = () => resolve(String(reader.result).split(',')[1]);
    reader.readAsDataURL(file);
  });
  const image = await invoke<string>('model_texture_png', { data, width: texture.width, height: texture.height, import: true });
  return textureRuleSchema.parse({ from: '#ffffff', to: '#ffffff', tolerance: 0, name: file.name.slice(0, 80), image });
}

export async function exportTexturePng(texture: ModelTexture, data: string) {
  const png = await invoke<string>('model_texture_png', { data, width: texture.width, height: texture.height, import: false });
  const url = URL.createObjectURL(new Blob([Uint8Array.from(atob(png), c => c.charCodeAt(0))], { type: 'image/png' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = (texture.id.split('/').at(-1) ?? 'texture').replace(/\.[^.]+$/, '') + '.png';
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
}
