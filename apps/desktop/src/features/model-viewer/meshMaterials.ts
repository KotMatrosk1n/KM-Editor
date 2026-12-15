/* SPDX-License-Identifier: GPL-3.0-only */
import type { AssetChange, ModelProperties, ModelTexture } from './modelTextureBridge';
import { Color, type MeshStandardMaterialParameters } from 'three';
import { pixels, textureFor, textureMap } from './meshExchange';

type Image = { width: number; height: number; pixels: string };
export function sample(image: ModelTexture): Image {
  return { width: image.thumbnailWidth, height: image.thumbnailHeight, pixels: image.pixels };
}
export function surface(material: string, images: ModelTexture[], properties: ModelProperties | null, edits: AssetChange[]) {
  const asset = properties?.materials.find(a => a.fields.some(f => f.material === material));
  const changes = edits.find(a => a.asset === asset?.id)?.changes;
  const fields = new Map(asset?.fields.filter(f => f.material === material).map(f => {
    const edit = changes?.find(c => c.key === f.key);
    return [f.name, edit ?? f];
  }));
  function bound(name: string) {
    const path = fields.get(name)?.text?.replaceAll('\\', '/').toLowerCase();
    if (!path) return;
    const matches = images.filter(t => {
      const id = t.id.replaceAll('\\','/').toLowerCase();
      return [path, path+'.bntx'].some(p => id === p || id.endsWith('/'+p));
    });
    return matches.find(t => t.materials.includes(material)) ?? (matches.length === 1 ? matches[0] : undefined);
  }
  const base = bound('BaseColorMap') ?? bound('Col0Tex') ?? textureFor(images, material);
  const mask = bound('LayerMaskMap');
  const color = fields.get('BaseColor')?.values ?? [1,1,1,1];
  const layers = [1,2,3,4].map(i => ({
    tint: fields.get('BaseColorLayer'+i)?.values,
    scale: fields.get('LayerMaskScale'+i)?.values[0] ?? 1
  }));
  const shadow = bound('EyelidShadowMaskMap');
  const opacity = Math.min(1,Math.max(0,(color[3] ?? 1)*(fields.get('ConstantAlpha')?.values[0] ?? 1)));
  const transparent = opacity < 1 || /blend/i.test(fields.get('Alpha')?.text ?? '');
  const cutoff = fields.get('DiscardValue')?.values[0] ?? 0;
  const glow = fields.get('EmissionIntensity')?.values[0] ??
    (/fire|flame/i.test(material) ? fields.get('OnGameEmissionVal')?.values[0] : 0) ?? 0;
  const emission = fields.get('EmissionColor')?.values ?? [1,1,1];
  return {base, mask, color, layers, shadow, opacity, transparent, cutoff, glow, emission};
}

// Keep lighting and cutout metadata out of the exported diffuse image.
const previews = new WeakMap<HTMLCanvasElement,ReturnType<typeof surface>>();
export function previewImage(recipe:ReturnType<typeof surface>) {
  if (!recipe.base) return;
  const canvas = materialImage(recipe,sample(recipe.base),recipe.mask && sample(recipe.mask),
    recipe.shadow && sample(recipe.shadow));
  previews.set(canvas,recipe);
  return canvas;
}
export function previewMap(canvas?:HTMLCanvasElement):MeshStandardMaterialParameters {
  if (!canvas) return {};
  const map = textureMap(canvas);
  const settings = previews.get(canvas);
  if (!settings) return {map};
  const {cutoff,transparent,opacity,glow,emission} = settings;
  return {map, alphaTest:Math.max(.001,cutoff),transparent,opacity,depthWrite:!transparent,
    emissive: new Color().fromArray(emission), emissiveMap:glow>0?map:null, emissiveIntensity:Math.max(0,glow)};
}

const linear = Array.from({length:256}, (_,i) => i<=10 ? i/3294.6 : ((i/255+.055)/1.055)**2.4);
const srgb = Array.from({length:4097}, (_,i) => {
  const v = i/4096;
  return Math.round(255*(v<=.0031308 ? v*12.92 : 1.055*v**(1/2.4)-.055));
});

// Bake the base and four tint layers used by the native preview. Masks contain
// independent channel values, including RGB at alpha zero. Never premultiply them.
export function materialImage(recipe: ReturnType<typeof surface>, image: Image, mask?: Image, shadow?: Image) {
  const {color, layers} = recipe;
  if (!mask && !shadow && color.slice(0,3).every(n => n===1)) return pixels(image.width,image.height,image.pixels);
  const width = Math.max(image.width, mask?.width ?? 0), height = Math.max(image.height, mask?.height ?? 0);
  const out = pixels(width,height), ctx = out.getContext('2d')!;
  ctx.drawImage(pixels(image.width,image.height,image.pixels),0,0,width,height);
  const frame = ctx.getImageData(0,0,width,height), data = frame.data;
  const lids = shadow ? atob(shadow.pixels) : '';
  const channels = mask ? atob(mask.pixels) : '';
  for(let y=0;y<height;y++) for(let x=0;x<width;x++) {
    const pos = 4*(y*width+x);
    const offset = mask ? 4*(Math.floor(y*mask.height/height)*mask.width+Math.floor(x*mask.width/width)) : 0;
    for(let c=0;c<3;c++) {
      let factor = 1;
      if (mask) for(let i=0;i<4;i++) {
        const layer = layers[i];
        if(layer.tint) factor += (layer.tint[c]-factor)*layer.scale*channels.charCodeAt(offset+i)/255;
      }
      if (shadow) {
        const at = 4*(Math.floor(y*shadow.height/height)*shadow.width+Math.floor(x*shadow.width/width));
        factor *= lids.charCodeAt(at+c)/255;
      }
      const value = linear[data[pos+c]]*color[c]*factor;
      data[pos+c] = srgb[Math.round(4096*Math.min(1, Math.max(0,value)))];
    }
  }
  ctx.putImageData(frame,0,0);
  return out;
}
