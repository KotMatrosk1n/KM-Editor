/* SPDX-License-Identifier: GPL-3.0-only */
import { Color, Triangle, Vector3 } from 'three';
import { span, xyz, type MeshFile } from './mesh';
import { pixels } from './meshExchange';
import type { Painting, PaintSettings } from './meshPaint';
import { importTexturePng, type TextureChange } from './modelTextureBridge';
import type { Pick } from './MeshViewport';

export async function collectPaintChanges(paints:Iterable<Painting>) {
  const batch:TextureChange[]=[];
  for(const item of new Set(paints)){
    const png = new File([await item.toPng()],'Paint.png',{type:'image/png'});
    const rule = await importTexturePng(item.texture,png);
    batch.push({texture:item.texture.id,sourceHash:item.texture.sourceHash,changes:[rule]});
  }
  return batch;
}

export function adjust(image:HTMLCanvasElement,hue:number,sat:number,light:number,map='color'){
  const {width:w,height:h}=image, out=pixels(w,h), ctx=out.getContext('2d')!;
  const data=image.getContext('2d')!.getImageData(0,0,w,h), src=data.data.slice();
  const y=(x:number,z:number)=>{
    const i=4*((z+h)%h*w+(x+w)%w);
    return (src[i]*.2126+src[i+1]*.7152+src[i+2]*.0722)/255;
  };
  const color=new Color(), normal=new Vector3();
  for(let i=0;i<src.length;i+=4){
    const x=i/4%w,z=Math.floor(i/4/w);
    if(map==='normal'){
      normal.set(y(x-1,z)-y(x+1,z),y(x,z+1)-y(x,z-1),.4).normalize();
      color.setRGB((normal.x+1)/2,(normal.y+1)/2,(normal.z+1)/2);
    }else if(map==='roughness')color.setScalar(1-y(x,z));
    else color.setRGB(src[i]/255,src[i+1]/255,src[i+2]/255).offsetHSL(hue/360,sat/100,light/100);
    data.data[i]=255*color.r;data.data[i+1]=255*color.g;data.data[i+2]=255*color.b;
  }
  ctx.putImageData(data,0,0);return out;
}

// Project the same tangent-plane brush into each intersecting UV triangle.
// UVs can be split or wrap around the edges of a texture.
export function projectStroke(file:MeshFile,hit:Pick,paints:Map<string,Painting>,brush:PaintSettings,stamp?:HTMLCanvasElement) {
  const [a,b,c]=hit.triangle.map(i=>xyz(file.shapes[hit.shape].vertices[i]));
  if(!a||!b||!c)return [];
  const axis=Triangle.getNormal(a,b,c,new Vector3());
  const right=new Vector3(0,Math.abs(axis.y)>.95?0:1,Math.abs(axis.y)>.95?1:0).cross(axis).normalize();
  const up=axis.clone().cross(right);
  const radius=span(file.shapes.flatMap(s=>s.vertices))*brush.width/1024;
  const applied=new Set<Painting>(), nearest=new Vector3();
  const source=stamp??pixels(128,128);
  if(!stamp){
    const ctx=source.getContext('2d')!;
    ctx.fillStyle=brush.color;ctx.beginPath();ctx.arc(64,64,64,0,Math.PI*2);ctx.fill();
  }
  for(const sign of brush.mirror?[1,-1]:[1]){
    const center=hit.point.clone();center.x*=sign;
    const normal=axis.clone();normal.x*=sign;
    for(const shape of file.shapes)for(const part of shape.parts){
      const paint=paints.get(part.material);
      if(!paint||!shape.slots.includes(6))continue;
      const {width:w,height:h}=paint.image;
      const ctx=paint.layers[paint.index].getContext('2d')!;
      for(let i=0;i<part.indices.length;i+=3){
        const vs=part.indices.slice(i,i+3).map(n=>shape.vertices[n]);
        const p=vs.map(v=>xyz(v));
        const tri=new Triangle(p[0],p[1],p[2]);
        if(tri.closestPointToPoint(center,nearest).distanceToSquared(center)>radius*radius ||
           tri.getNormal(nearest).dot(normal)<.1)continue;
        const [o,d,e]=p.map(v=>{
          v.sub(center);v.x*=sign;
          return [(1+v.dot(right)/radius)*source.width/2,(1-v.dot(up)/radius)*source.height/2];
        });
        const x=d[0]-o[0],y=d[1]-o[1],z=e[0]-o[0],q=e[1]-o[1],det=x*q-y*z;
        if(Math.abs(det)<1e-7)continue;
        const [u,v,r]=vs.map(row=>[row[6]*w,(1-row[7])*h]);
        const coeff=(j:number)=>[((v[j]-u[j])*q-(r[j]-u[j])*y)/det,((r[j]-u[j])*x-(v[j]-u[j])*z)/det];
        const [xx,xy]=coeff(0),[yx,yy]=coeff(1);
        if(!applied.has(paint)){paint.record();applied.add(paint);}
        const tx=Math.floor(u[0]/w),ty=Math.floor(u[1]/h);
        for(let m=tx-1;m<=tx+1;m++)for(let n=ty-1;n<=ty+1;n++){
          if(Math.max(u[0],v[0],r[0])<m*w||Math.min(u[0],v[0],r[0])>(m+1)*w||
             Math.max(u[1],v[1],r[1])<n*h||Math.min(u[1],v[1],r[1])>(n+1)*h)continue;
          ctx.save();ctx.translate(-m*w,-n*h);ctx.beginPath();
          ctx.moveTo(u[0],u[1]);ctx.lineTo(v[0],v[1]);ctx.lineTo(r[0],r[1]);ctx.closePath();ctx.clip();
          ctx.transform(xx,yx,xy,yy,u[0]-xx*o[0]-xy*o[1],u[1]-yx*o[0]-yy*o[1]);
          ctx.globalAlpha=brush.opacity/100;
          if(brush.brush==='eraser')ctx.globalCompositeOperation='destination-out';
          ctx.drawImage(source,0,0);ctx.restore();
        }
      }
    }
  }
  applied.forEach(p=>p.render());
  return [...applied];
}
