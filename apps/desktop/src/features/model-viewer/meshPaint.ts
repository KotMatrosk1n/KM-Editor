/* SPDX-License-Identifier: GPL-3.0-only */
import { invoke } from '@tauri-apps/api/core';
import { pixels } from './meshExchange';
import type { Shape, Part } from './mesh';
import type { ModelTexture } from './modelTextureBridge';

export function layout(s: Shape, part: Part, slot: number, w: number, h: number, fill: boolean) {
  const canvas = pixels(w,h), ctx = canvas.getContext('2d')!;
  ctx.fillStyle = ctx.strokeStyle = '#ffffff';
  for (let i=0; i<part.indices.length; i+=3) {
    const a = part.indices.slice(i,i+3).map(n => s.vertices[n]);
    const u = Math.floor(a[0][slot]), v = Math.floor(a[0][slot+1]);
    ctx.beginPath();
    for (const p of a) ctx.lineTo((p[slot]-u)*w,(1-p[slot+1]+v)*h);
    ctx.closePath();
    if (fill) ctx.fill();
    ctx.stroke();
  }
  return canvas;
}
export function png(canvas: HTMLCanvasElement) {
  return new Promise<Blob>((ok,fail) => canvas.toBlob(data => data ? ok(data) : fail(Error('png'))));
}
export type PaintSettings = {
  brush: string; color: string; second: string; width: number; opacity: number; mirror: boolean; mask: boolean;
};
const copy = (from: HTMLCanvasElement) => {
  const out = pixels(from.width,from.height);
  out.getContext('2d')!.drawImage(from,0,0);
  return out;
};
export class Painting {
  // Paint RGB independently of alpha, which can be a separate mask channel.
  private alpha?: Uint8Array;
  static fromPixels(texture:ModelTexture, raw:string, mask:HTMLCanvasElement) {
    const {width,height} = texture;
    const bytes = atob(raw), rgb = new Uint8ClampedArray(width*height*4);
    if(bytes.length!==rgb.length) throw Error('size');
    const alpha = new Uint8Array(width*height);
    for(let i=0;i<rgb.length;i+=4) {
      rgb[i]=bytes.charCodeAt(i); rgb[i+1]=bytes.charCodeAt(i+1); rgb[i+2]=bytes.charCodeAt(i+2);
      alpha[i/4]=bytes.charCodeAt(i+3); rgb[i+3]=255;
    }
    const base = pixels(width,height);
    base.getContext('2d')!.putImageData(new ImageData(rgb,width,height),0,0);
    const paint = new Painting(texture,base,mask);
    if(alpha.some(a=>a!==255)) paint.alpha=alpha;
    return paint;
  }
  snapshot(){
    const read=(a:HTMLCanvasElement)=>a.getContext('2d')!.getImageData(0,0,a.width,a.height);
    return {texture:this.texture,base:read(this.base),mask:read(this.mask),layers:this.layers.map(read),index:this.index,alpha:this.alpha};
  }
  static restore(v:ReturnType<Painting['snapshot']>){
    const draw=(img:ImageData)=>{
      const c=pixels(img.width,img.height);
      c.getContext('2d')!.putImageData(img,0,0);
      return c;
    };
    const result=new Painting(v.texture,draw(v.base),draw(v.mask));
    result.layers=v.layers.map(draw);result.index=v.index;result.alpha=v.alpha;result.render();
    return result;
  }
  channel(layer:HTMLCanvasElement,channel:number) {
    const {width:w,height:h}=this.image;
    if(layer.width!==w||layer.height!==h)throw Error('size');
    const next=layer.getContext('2d')!.getImageData(0,0,w,h).data;
    this.record();
    if(channel===3)this.alpha=Uint8Array.from({length:w*h},(_,i)=>next[4*i]);
    else if(channel<0)this.layers[this.index]=layer;
    else {
      const ctx=this.image.getContext('2d')!;
      const rgb=ctx.getImageData(0,0,w,h);
      for(let i=0;i<next.length;i+=4)rgb.data[i+channel]=next[i];
      this.layers[this.index].getContext('2d')!.putImageData(rgb,0,0);
    }
    this.render();
  }
  channelImage(channel:number){
    if(channel<0)return this.image;
    const result=copy(this.image),ctx=result.getContext('2d')!;
    const image=ctx.getImageData(0,0,result.width,result.height);
    for(let i=0;i<image.data.length;i+=4){
      const value=channel===3?this.alpha?.[i/4]??255:image.data[i+channel];
      image.data.fill(value,i,i+3);
    }
    ctx.putImageData(image,0,0);
    return result;
  }
  rgba() {
    const {width,height}=this.image;
    const data=this.image.getContext('2d')!.getImageData(0,0,width,height).data;
    if(this.alpha) for(let i=0;i<this.alpha.length;i++) data[4*i+3]=this.alpha[i];
    return data;
  }
  async toPng() {
    if(!this.alpha) return png(this.image);
    const rgba=this.rgba(), chunks:string[]=[];
    for(let i=0;i<rgba.length;i+=16384) chunks.push(String.fromCharCode(...rgba.subarray(i,i+16384)));
    const {width,height}=this.image;
    const result=await invoke<string>('model_texture_png',{data:btoa(chunks.join('')),width,height,import:false});
    return new Blob([Uint8Array.from(atob(result),c=>c.charCodeAt(0))],{type:'image/png'});
  }
  image: HTMLCanvasElement;
  layers: HTMLCanvasElement[];
  index = 0;
  history: {layer:number; canvas:HTMLCanvasElement; alpha?:Uint8Array}[] = [];
  future: typeof this.history = [];
  origin?: number[];
  offset?: number[];
  last?: number[];
  outside?: HTMLCanvasElement;
  constructor(public texture: ModelTexture, public base: HTMLCanvasElement, public mask: HTMLCanvasElement) {
    this.image = copy(base);
    this.layers = [pixels(base.width,base.height)];
  }
  render() {
    const ctx = this.image.getContext('2d')!;
    ctx.clearRect(0,0,this.image.width,this.image.height);
    ctx.drawImage(this.base,0,0);
    for (const layer of this.layers) ctx.drawImage(layer,0,0);
  }
  record() {
    this.future = [];
    this.history.push({layer:this.index,canvas:copy(this.layers[this.index]),alpha:this.alpha});
    const cap = Math.max(1,Math.floor(30000000/(this.image.width*this.image.height)));
    if (this.history.length>Math.min(24,cap)) this.history.shift();
  }
  undo(redo: boolean) {
    const entry = (redo ? this.future : this.history).pop();
    if (!entry) return;
    this.index = entry.layer;
    (redo ? this.history : this.future).push({layer:this.index,canvas:this.layers[this.index],alpha:this.alpha});
    this.alpha=entry.alpha;
    this.layers[this.index] = entry.canvas;
    this.render();
  }
  dab(u:number,v:number,s: PaintSettings, sample:boolean) {
    const {width:w,height:h} = this.image;
    const x = Math.floor((u-Math.floor(u))*w), y = Math.floor((v-Math.floor(v))*h);
    if (sample) {
      this.origin = [x,y];
      return '#' + Array.from(this.image.getContext('2d')!.getImageData(x,y,1,1).data.slice(0,3))
        .map(n=>n.toString(16).padStart(2,'0')).join('');
    }
    if (s.brush === 'clone' && !this.origin) return;
    if (!this.last) {
      this.record();
      this.offset = this.origin && [this.origin[0]-x,this.origin[1]-y];
      this.outside = undefined;
      if (s.mask) {
        this.outside = copy(this.layers[this.index]);
        const keep = this.outside.getContext('2d')!;
        keep.globalCompositeOperation = 'destination-out';
        keep.drawImage(this.mask,0,0);
      }
    }
    const layer = this.layers[this.index], ctx = layer.getContext('2d')!;
    ctx.save();
    ctx.fillStyle = s.color;
    ctx.globalAlpha = s.opacity/100;
    const r = s.brush === 'pencil' ? .5 : s.width/2;
    if (s.brush === 'fill' || s.brush === 'gradient') {
      if (s.brush === 'gradient') {
        const gradient = ctx.createLinearGradient(0,0,0,h);
        gradient.addColorStop(0,s.color); gradient.addColorStop(1,s.second);
        ctx.fillStyle = gradient;
      }
      ctx.fillRect(0,0,w,h);
    } else {
      if (s.brush === 'eraser') ctx.globalCompositeOperation = 'destination-out';
      const stamp = (a:number,b:number) => {
        ctx.save();
        if (s.brush==='pencil') ctx.fillRect(Math.floor(a),Math.floor(b),1,1);
        else if (s.brush === 'clone' && this.offset) {
          ctx.beginPath(); ctx.arc(a,b,r,0,Math.PI*2); ctx.clip();
          ctx.drawImage(this.image,-this.offset[0],-this.offset[1]);
        } else {
          ctx.beginPath(); ctx.arc(a,b,r,0,Math.PI*2); ctx.fill();
        }
        ctx.restore();
      };
      const [px,py] = this.last ?? [x,y];
      const distance = Math.hypot(px-x,py-y);
      const steps = distance>Math.max(w,h)*.1 ? 1 : Math.max(1, Math.ceil(distance/Math.max(1,r*.45)));
      for (let i=1;i<=steps;i++) {
        const a=px+(x-px)*i/steps,b=py+(y-py)*i/steps;
        stamp(a,b);
        if (s.mirror) stamp(w-1-a,b);
      }
    }
    ctx.restore();
    if (s.mask) {
      ctx.globalCompositeOperation='destination-in';
      ctx.drawImage(this.mask,0,0);
      if (this.outside) {
        ctx.globalCompositeOperation='destination-over';
        ctx.drawImage(this.outside,0,0);
      }
      ctx.globalCompositeOperation='source-over';
    }
    this.last=[x,y]; this.render(); return undefined;
  }
}
// Exchange uncompressed RGBA8 with programs supporting the legacy DDS header.
export function dds(canvas:HTMLCanvasElement,rgba?:Uint8ClampedArray) {
  const {width:w,height:h} = canvas;
  const header = new Uint32Array(32);
  header.set([0x20534444,124,0x100f,h,w,w*4]);
  header.set([32,0x41,0,32,0xff,0xff00,0xff0000,0xff000000,0x1000],19);
  const data = rgba ?? canvas.getContext('2d')!.getImageData(0,0,w,h).data;
  return new Blob([header,new Uint8Array(data)]);
}
export async function readLayer(file:File,w:number,h:number) {
  if (file.size > 68000000) throw Error('size');
  const canvas = pixels(w,h),ctx = canvas.getContext('2d')!;
  if (/\.dds$/i.test(file.name)) {
    const bytes = await file.arrayBuffer();
    const a = new Uint32Array(bytes,0,32);
    if (a[0]!==0x20534444 || a[1]!==124 || a[3]!==h || a[4]!==w || a[21] || a[22]!==32 ||
      a[26]!==0xff000000 || a[24]!==0xff00 || ![0xff,0xff0000].includes(a[23]) || a[25]!==0xff00ff-a[23]) throw Error('dds');
    const data = new Uint8ClampedArray(bytes,128,4*w*h);
    if (a[23]===0xff0000) for(let i=0;i<data.length;i+=4) [data[i],data[i+2]] = [data[i+2],data[i]];
    ctx.putImageData(new ImageData(data,w,h),0,0);
  } else {
    const bitmap = await createImageBitmap(file);
    if (bitmap.width!==w || bitmap.height!==h) { bitmap.close(); throw Error('size'); }
    ctx.drawImage(bitmap,0,0); bitmap.close();
  }
  return canvas;
}

type ProjectedImage = readonly [string, ReturnType<Painting['snapshot']> | null];

// Materials can share an image. Keep one copy of its layers and one change on staging.
export function captureProjection(paints: Map<string, Painting>, active: Painting) {
  const snapshots = new Map<Painting, ReturnType<Painting['snapshot']>>();
  return Array.from(paints, ([id, image]): ProjectedImage => {
    if (image === active) return [id, null];
    if (!snapshots.has(image)) snapshots.set(image, image.snapshot());
    return [id, snapshots.get(image)!];
  });
}

export function restoreProjection(projected: ProjectedImage[], active: Painting) {
  const images = new Map([[active.texture.id, active]]);
  return new Map(projected.map(([material, state]) => {
    if (!state) return [material, active] as const;
    const id = state.texture.id;
    if (!images.has(id)) images.set(id, Painting.restore(state));
    return [material, images.get(id)!] as const;
  }));
}
