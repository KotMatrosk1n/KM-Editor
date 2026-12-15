/* SPDX-License-Identifier: GPL-3.0-only */
import type { MeshFile } from './mesh';
import { Matrix4, Quaternion } from 'three';
import { degrees, evaluator, paths, type Rig, type Sheet } from './motion';

// FBX 7.4. Each node has absolute end offsets and an uncompressed property list.
type Property = string | number | bigint | { double: number } | Float32Array | Int32Array | BigInt64Array;
type Node = { label: string; fields: Property[]; children: Node[] };
const node = (label: string, fields: Property[] = [], children: Node[] = []): Node => ({ label, fields, children });
const double = (value: number) => ({ double: value });
const property = (name: string, type: string, ...values: Property[]) =>
  node('P', [name, type, '', type.startsWith('Lcl ') ? 'A' : '', ...values]);

function binary(tree: Node[]) {
  const parts: BlobPart[] = [];
  const encoder = new TextEncoder();
  let offset = 0;
  function bytes(data: Uint8Array<ArrayBuffer>) {
    parts.push(data);
    offset += data.byteLength;
    return new DataView(data.buffer, data.byteOffset, data.byteLength);
  }
  const reserve = (count: number) => bytes(new Uint8Array(count));
  const string = (value: string) => bytes(encoder.encode(value));
  function write(n: Node) {
    const header = reserve(13);
    header.setUint32(4, n.fields.length, true);
    header.setUint8(12, string(n.label).byteLength);
    const start = offset;
    for (const value of n.fields) {
      if (typeof value === 'string') {
        string('S');
        const size = reserve(4);
        size.setUint32(0, string(value).byteLength, true);
      } else if (typeof value === 'number') {
        string('I'); reserve(4).setInt32(0, value, true);
      } else if (typeof value === 'bigint') {
        string('L'); reserve(8).setBigInt64(0, value, true);
      } else if ('double' in value) {
        string('D'); reserve(8).setFloat64(0, value.double, true);
      } else {
        string(value instanceof BigInt64Array ? 'l' : value instanceof Float32Array ? 'f' : 'i');
        const array = reserve(12);
        array.setUint32(0, value.length, true);
        array.setUint32(8, value.byteLength, true);
        bytes(new Uint8Array(value.buffer as ArrayBuffer, value.byteOffset, value.byteLength));
      }
    }
    header.setUint32(8, offset - start, true);
    for (const child of n.children) write(child);
    if (n.children.length) reserve(13);
    header.setUint32(0, offset, true);
  }
  string('Kaydara FBX Binary  \x00\x1a\x00');
  reserve(4).setUint32(0, 7400, true);
  for (const n of tree) write(n);
  reserve(13);
  bytes(new Uint8Array([250,188,171,9,208,200,212,102,177,118,251,131,28,247,38,126]));
  reserve(16 - offset % 16);
  reserve(4);
  reserve(4).setUint32(0, 7400, true);
  reserve(120);
  bytes(new Uint8Array([248,90,140,106,222,245,217,126,236,233,12,227,117,143,41,11]));
  return new Blob(parts);
}

export function exportFbx(rig: Rig, sheet: Sheet, file?: MeshFile) {
  const { bones, clip } = rig;
  const at = evaluator(rig, sheet);
  const times = BigInt64Array.from({ length: clip.frames }, (_, f) => BigInt(Math.round(f * 46186158000 / clip.rate)));
  const end = times[times.length - 1];
  const objects: Node[] = [], links: Node[] = [];
  const link = (child: bigint, parent: bigint, path?: string) =>
    links.push(node('C', path ? ['OP', child, parent, path] : ['OO', child, parent]));
  const props = (...children: Node[]) => node('Properties70', [], children);
  const stack = 1n, layer = 2n;
  let id = 3n;
  objects.push(node('AnimationStack', [stack, clip.id + '\0\x01AnimStack', ''], [props(
    property('LocalStart', 'KTime', 0n), property('LocalStop', 'KTime', end),
    property('ReferenceStart', 'KTime', 0n), property('ReferenceStop', 'KTime', end))]));
  objects.push(node('AnimationLayer', [layer, 'Motion\0\x01AnimLayer', ''], [node('Version', [100])]));
  link(layer, stack);
  const ids = bones.map(() => id++);
  const labels = { translation: 'Lcl Translation', rotation: 'Lcl Rotation', scale: 'Lcl Scaling' };
  const convert = (v: number[]) => v.length === 4 ? degrees(new Quaternion().fromArray(v)) : v;
  for (const [i, b] of bones.entries()) {
    const attr = id++;
    objects.push(node('NodeAttribute', [attr, b.name + '\0\x01NodeAttribute', 'LimbNode'], [node('TypeFlags', ['Skeleton'])]));
    objects.push(node('Model', [ids[i], b.name + '\0\x01Model', 'LimbNode'], [node('Version', [232]),
      props(property('RotationOrder', 'enum', 5), ...paths.map(p => property(labels[p], labels[p], ...convert(b[p]).map(double))))]));
    link(attr, ids[i]); link(ids[i], ids[b.parent] ?? 0n);
  }
  if (file) for (const s of file.shapes) for (const p of s.parts) {
    const geometry = id++, model = id++, material = id++;
    const attribute = (kind: string, slot: number, count: number, key: string) =>
      node('LayerElement' + kind, [0], [node('Version', [101]), node('Name', [kind]),
        node('MappingInformationType', ['ByPolygonVertex']), node('ReferenceInformationType', ['Direct']),
        node(key, [Float32Array.from(p.indices.flatMap(n => s.vertices[n].slice(slot, slot + count)))])]);
    objects.push(node('Geometry', [geometry, s.name + '\0\x01Geometry', 'Mesh'], [
      node('Vertices', [Float32Array.from(s.vertices.flatMap(v => v.slice(0,3)))]),
      node('PolygonVertexIndex', [Int32Array.from(p.indices, (n,i) => i % 3 === 2 ? -1 - n : n)]),
      attribute('Normal', 3, 3, 'Normals'), attribute('UV', 6, 2, 'UV'),
      node('Layer', [0], [node('Version', [100]), ...['Normal', 'UV'].map(kind =>
        node('LayerElement', [], [node('Type', ['LayerElement' + kind]), node('TypedIndex', [0])]))])
    ]));
    objects.push(node('Model', [model, s.name + '\0\x01Model', 'Mesh'], [node('Version', [232]), props()]));
    objects.push(node('Material', [material, p.material + '\0\x01Material', ''], [node('ShadingModel', ['phong'])]));
    link(geometry, model); link(material, model); link(model, ids[s.rigid] ?? 0n);
    if (!s.slots.includes(8)) continue;
    const skin = id++;
    objects.push(node('Deformer', [skin, s.name + '\0\x01Deformer', 'Skin'], [node('Version', [101])]));
    link(skin, geometry);
    for (const [j, index] of file.joints.entries()) {
      if (index < 0) continue;
      const indices: number[] = [], weights: number[] = [];
      s.vertices.forEach((v,i) => {
        for (let k = 0; k < 4; k++) if (v[8+k] === j && v[12+k]) { indices.push(i); weights.push(v[12+k]); }
      });
      if (!indices.length) continue;
      const bone = file.bones[index], cluster = id++;
      const target = bones.findIndex(b => b.name === bone.name);
      if (target < 0) throw Error('joint');
      objects.push(node('Deformer', [cluster, bone.name + '\0\x01SubDeformer', 'Cluster'], [
        node('Version', [100]), node('Indexes', [Int32Array.from(indices)]), node('Weights', [Float32Array.from(weights)]),
        node('Transform', [Float32Array.from(new Matrix4().elements)]),
        node('TransformLink', [Float32Array.from(new Matrix4().fromArray(bone.inverseBind).invert().elements)])]));
      link(cluster, skin); link(ids[target], cluster);
    }
  }
  for (const { bone } of clip.tracks) for (const path of paths) {
    const samples = Array.from({ length: clip.frames }, (_, f) => convert(at(bone, path, f)));
    const curveNode = id++;
    const axes = ['d|X', 'd|Y', 'd|Z'];
    objects.push(node('AnimationCurveNode', [curveNode, labels[path][4] + '\0\x01AnimCurveNode', ''],
      [props(...axes.map((axis, i) => property(axis, 'Number', double(samples[0][i]))))]));
    link(curveNode, layer); link(curveNode, ids[bone], labels[path]);
    for (const [i, axis] of axes.entries()) {
      const curve = id++;
      let last = samples[0][i];
      const values = Float32Array.from(samples, sample => {
        let angle = sample[i];
        if (path === 'rotation') angle += 360 * Math.round((last - angle) / 360);
        return last = angle;
      });
      objects.push(node('AnimationCurve', [curve, '\0\x01AnimCurve', ''], [
        node('Default', [double(values[0])]), node('KeyVer', [4008]), node('KeyTime', [times]), node('KeyValueFloat', [values]),
        node('KeyAttrFlags', [new Int32Array([4])]), node('KeyAttrDataFloat', [new Float32Array(4)]),
        node('KeyAttrRefCount', [new Int32Array([times.length])])
      ]));
      link(curve, curveNode, axis);
    }
  }
  return binary([
    node('FBXHeaderExtension', [], [node('FBXHeaderVersion', [1003]), node('FBXVersion', [7400]), node('Creator', ['KM Editor'])]),
    node('GlobalSettings', [], [node('Version', [1000]), props(property('UpAxis', 'int', 1), property('UpAxisSign', 'int', 1),
      property('FrontAxis', 'int', 2), property('FrontAxisSign', 'int', -1), property('CoordAxis', 'int', 0),
      property('CoordAxisSign', 'int', 1), property('UnitScaleFactor', 'double', double(1)),
      property('TimeMode', 'enum', 14), property('CustomFrameRate', 'double', double(clip.rate)),
      property('TimeSpanStart', 'KTime', 0n), property('TimeSpanStop', 'KTime', end))]),
    node('Objects', [], objects), node('Connections', [], links)
  ]);
}
