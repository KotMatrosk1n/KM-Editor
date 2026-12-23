/* SPDX-License-Identifier: GPL-3.0-only */
import { NumberDraftInput } from '../../components/NumberDraftInput';
import type { XYZ } from './motion';
export function numeric(label:string, value:number, change:(n:number)=>void, min=-1000000,max=1000000,step=1) {
  return <label>{label}<NumberDraftInput min={min} max={max} step={step} integer={step===1} value={value} onChange={change}/></label>;
}
export function coords(label:string, value:XYZ, onChange:(v:XYZ)=>void){
  return <div className="km-coords">{label}{value.map((n,i)=><span key={i}>{numeric('XYZ'[i],n,x=>{
    const next:XYZ=[...value];next[i]=x;onChange(next);
  },-1000000,1000000,.01)}</span>)}</div>;
}
