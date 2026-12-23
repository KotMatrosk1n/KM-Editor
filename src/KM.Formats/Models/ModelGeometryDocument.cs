// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Text.Json;

namespace KM.Formats.Models;

/// <summary>Native vertex channels. A change addresses a shape, a vertex and a channel, never a byte offset.</summary>
public static partial class ModelGeometryDocument
{
    private sealed record Field(int Slot, int At, int Format, int Count)
    {
        public int Size => Format is 20 or 22 ? 1 : Format is 39 or 43 ? 2 : 4;
        public float Read(ModelBuffer b, int p) => Format switch
        {
            20 => b.U8(p) / 255f, 22 => b.U8(p), 39 => b.U16(p) / 65535f,
            43 => (float)BitConverter.UInt16BitsToHalf(b.U16(p)),
            48 or 51 or 54 => b.Float(p), _ => throw Invalid()
        };
        public void Write(Span<byte> output, float value)
        {
            if (!float.IsFinite(value) || Math.Abs(value) > (Format == 43 ? 65504 : 1000000)) throw Invalid();
            switch (Format)
            {
                case 20: output[0] = checked((byte)Math.Round(value * 255)); break;
                case 22: output[0] = checked((byte)value); break;
                case 39: BinaryPrimitives.WriteUInt16LittleEndian(output, checked((ushort)Math.Round(value * 65535))); break;
                case 43: BinaryPrimitives.WriteHalfLittleEndian(output, (Half)value); break;
                case 48 or 51 or 54: BinaryPrimitives.WriteSingleLittleEndian(output, value); break;
                default: throw Invalid();
            }
        }
    }
    public sealed record Part(string Material, int[] Indices);
    private sealed record Layout(string Name, int Start, int Count, int Stride, Field[] Fields, Part[] Parts, int Rigid);
    private sealed record Mesh(ModelTextureResource Resource, PreviewBone[] Bones, int[] Joints, Layout[] Shapes, string Binding, string[] AvailableMaterials, ModelTextureResource? Descriptor = null);
    private static InvalidDataException Invalid() => new("The mesh layout or vertex edit is invalid.");
    private static int Value(ModelBuffer b, int table, int field) => checked((int)b.Value(table, field));
    private static int[] Triangles(ModelBuffer data, int start, int length, int width, int count)
    {
        if (length % 3 != 0 || length > 3000000) throw Invalid();
        var indices = new int[length];
        for (var i = 0; i < length; i++)
        {
            var at = checked(start + width * i);
            indices[i] = width == 2 ? data.U16(at) : checked((int)data.U32(at));
            if (indices[i] >= count) throw Invalid();
        }
        return indices;
    }
    private static Layout Shape(string name, int start, int length, int stride, List<Field> fields, int rigid, Func<int, Part[]> parts)
    {
        if (stride is < 12 or > 512 || length == 0 || length % stride != 0 || length / stride > 500000
            || fields.Any(f => f.At + f.Size * f.Count > stride || f.At < 0 || f.At > stride)
            || !fields.Any(f => f is { Slot: 0, Format: 51 }) || fields.DistinctBy(f => f.Slot).Count() != fields.Count
            || fields.Any(f => f.Slot == 8) != fields.Any(f => f.Slot == 12)) throw Invalid();
        return new(name, start, length / stride, stride, fields.ToArray(), parts(length / stride), rigid);
    }
    private static Mesh Packed(ModelTextureResource resource)
    {
        var data = new ModelBuffer(resource.Bytes);
        var rig = SwShPreviewRig.Read(data);
        var materials = data.Tables(data.Root, 6, 256);
        var meshes = data.Tables(data.Root, 7, 256);
        var layouts = data.Tables(data.Root, 8, 256).Select((shape, index) =>
        {
            var fields = new List<Field>();
            var stride = 0;
            foreach (var attr in data.Tables(shape, 1, 32))
            {
                int Byte(int field) => data.Field(attr, field) is var at && at != 0 ? data.U8(at) : 0;
                var slot = Byte(0) switch { 0 => 0, 1 => 3, 2 => 18, 3 => 6, 4 => 16, 11 => 8, 12 => 12, _ => -1 };
                var format = Byte(1) switch { 0 => 51, 1 => 43, 3 => 22, 8 => 20, _ => throw Invalid() };
                var components = Value(data, attr, 2);
                var field = new Field(slot, stride, format, slot is 6 or 16 ? 2 : slot is 8 or 12 ? 4 : 3);
                if (components is < 1 or > 4 || slot >= 0 && components < field.Count) throw Invalid();
                if (slot >= 0) fields.Add(field);
                stride += components * field.Size;
            }
            var mesh = meshes.FirstOrDefault(m => data.Value(m, 1) == index);
            var bone = fields.Any(f => f.Slot == 8) || mesh == 0 ? -1 : Value(data, mesh, 0);
            var (start, length) = data.Vector(shape, 2, 1, data.Length);
            return Shape("Mesh " + (index + 1), start, length, stride, fields, bone, count =>
                data.Tables(shape, 0, 128).Select(p =>
                {
                    var (at, size) = data.Vector(p, 1, 2, 3000000);
                    var mat = Value(data, p, 0);
                    if (mat >= materials.Length) throw Invalid();
                    return new Part(data.Text(materials[mat], 0) ?? "", Triangles(data, at, size, 2, count));
                }).ToArray());
        }).ToArray();
        return new(resource, rig.Bones, rig.Skin, layouts, ModelTextureIntent.Hash(resource.Bytes),
            materials.Select(t => data.Text(t, 0) ?? throw Invalid()).ToArray());
    }
    private static Mesh Open(ModelTextureResource[] resources, ModelTextureResource resource)
    {
        if (Path.GetExtension(resource.Id) == ".gfbmdl") return Packed(resource);
        var meta = resources.SingleOrDefault(r =>
        {
            if (Path.GetExtension(r.Id) != ".trmsh") return false;
            var m = new ModelBuffer(r.Bytes);
            return TrinityPreviewReader.Resolve(r.Id, m.Text(m.Root, 2) ?? "") == resource.Id;
        }) ?? throw Invalid();
        var materials = new HashSet<string>(StringComparer.Ordinal);
        var skeletonId = resources.Where(r => Path.GetExtension(r.Id) == ".trmdl").Select(r =>
        {
            var model = new ModelBuffer(r.Bytes);
            if (!model.Tables(model.Root, 1, 32).Any(t => TrinityPreviewReader.Resolve(r.Id, model.Text(t, 0) ?? "") == meta.Id))
                return null;
            var (start, count) = model.Vector(model.Root, 3, 4, 256);
            for (var i = 0; i < count; i++)
            {
                var pathId = TrinityPreviewReader.Resolve(r.Id, model.StringAt(start + i * 4));
                if (resources.FirstOrDefault(a => a.Id == pathId) is not { } source || Path.GetExtension(pathId) != ".trmtr") continue;
                var data = new ModelBuffer(source.Bytes);
                foreach (var t in data.Tables(data.Root, 1, 256)) materials.Add(data.Text(t, 0) ?? throw Invalid());
            }
            var link = model.Table(model.Root, 2);
            return link != 0 && model.Text(link, 0) is { Length: > 0 } path ? TrinityPreviewReader.Resolve(r.Id, path) : null;
        }).OfType<string>().Distinct().SingleOrDefault();
        var skeleton = resources.SingleOrDefault(r => r.Id == skeletonId);
        var bones = skeleton == null ? [] : PreviewRigReader.Skeleton(new(skeleton.Bytes));
        var joints = Enumerable.Repeat(-1, bones.Length).ToArray();
        for (var i = 0; i < bones.Length; i++)
            if (bones[i].Joint >= 0 && bones[i].Joint < joints.Length) joints[bones[i].Joint] = i;
        var info = new ModelBuffer(meta.Bytes);
        var data = new ModelBuffer(resource.Bytes);
        var groups = data.Tables(data.Root, 1, 128);
        var shapes = info.Tables(info.Root, 1, 128);
        if (shapes.Length != groups.Length) throw Invalid();
        var layouts = shapes.Select((shape, i) =>
        {
            var declarations = info.Tables(shape, 3, 128);
            var streams = data.Tables(groups[i], 1, 128);
            if (declarations.Length == 0 || declarations.Length != streams.Length) throw Invalid();
            var stride = Value(info, info.Tables(declarations[0], 1, 16).Single(), 0);
            var fields = new List<Field>();
            foreach (var attr in info.Tables(declarations[0], 0, 32))
            {
                int Get(int n) => Value(info, attr, n);
                var slot = (Get(1), Get(2)) switch
                {
                    (1, 0) => 0, (2, 0) => 3, (3, 0) => 18, (6, 0) => 6, (6, 1) => 16, (7, 0) => 8, (8, 0) => 12, _ => -1
                };
                if (slot >= 0) fields.Add(new(slot, Get(4), Get(3), slot is 6 or 16 ? 2 : slot is 8 or 12 ? 4 : 3));
            }
            var (start, length) = data.Vector(streams[0], 0, 1, data.Length);
            var (at, size) = data.Vector(data.Tables(groups[i], 0, 16).Single(), 0, 1, data.Length);
            var width = Value(info, shape, 2) switch { 1 => 2, 2 => 4, _ => throw Invalid() };
            return Shape(info.Text(shape, 0) ?? "", start, length, stride, fields, -1, count =>
                info.Tables(shape, 4, 128).Select(p =>
                {
                    var first = Value(info, p, 1);
                    var n = Value(info, p, 0);
                    if (checked(first + n) > size / width) throw Invalid();
                    return new Part(info.Text(p, 3) ?? "", Triangles(data, at + first * width, n, width, count));
                }).ToArray());
        }).ToArray();
        return new(resource, bones, joints, layouts, ModelTextureIntent.Hash(meta.Bytes) + ModelTextureIntent.Hash(skeleton?.Bytes ?? []), materials.ToArray(), meta);
    }
    internal static PreviewBone[] AnimationTargets(IEnumerable<ModelTextureResource> assets)
    {
        var resources = assets.ToArray();
        var primary = resources.FirstOrDefault(a => Path.GetExtension(a.Id) is ".gfbmdl" or ".trmbf") ?? throw Invalid();
        return Open(resources, primary).Bones;
    }

    public static object Read(ModelTextureResource[] resources)
    {
        var total = 0;
        return new { Files = resources.Where(r => Path.GetExtension(r.Id) is ".gfbmdl" or ".trmbf").Select(r =>
        {
            var mesh = Open(resources, r);
            var data = new ModelBuffer(r.Bytes);
            total = checked(total + mesh.Shapes.Sum(s => s.Count));
            if (total > 500000) throw Invalid();
            return new { r.Id, SourceHash = ModelTextureIntent.Hash(r.Bytes), mesh.Binding, mesh.Bones, mesh.Joints, mesh.AvailableMaterials,
                Descriptor = mesh.Descriptor is { } d ? new { d.Id, SourceHash = ModelTextureIntent.Hash(d.Bytes) } : null,
                Shapes = mesh.Shapes.Select(s => new { s.Name, s.Parts, s.Rigid, Slots = s.Fields.Select(f => f.Slot),
                    Vertices = Enumerable.Range(0, s.Count).Select(i =>
                    {
                        var v = new float[21];
                        foreach (var f in s.Fields)
                            for (var c = 0; c < f.Count; c++)
                                v[f.Slot + c] = f.Read(data, s.Start + i * s.Stride + f.At + c * f.Size);
                        if (v.Any(x => !float.IsFinite(x))) throw Invalid();
                        return v;
                    }).ToArray() }).ToArray() };
        }).ToArray() };
    }
    private sealed record Patch(string Binding, float[][] Edits, RebuildShape?[]? Topology = null, string? Buffer = null,
        string? Rig = null, ModelStructureDocument.Operation[]? Extensions = null);
    public static byte[] Apply(IEnumerable<ModelTextureResource> assets, ModelTextureIntent intent)
    {
        var resources = assets.ToArray();
        var target = resources.SingleOrDefault(r => r.Id == intent.Texture) ?? throw Invalid();
        if (ModelTextureIntent.Hash(target.Bytes) != intent.SourceHash) throw Invalid();
        var patch = JsonSerializer.Deserialize<Patch>(intent.Geometry!, JsonSerializerOptions.Web) ?? throw Invalid();
        var resource = patch.Buffer is null ? target :
            resources.SingleOrDefault(a => a.Id == patch.Buffer && Path.GetExtension(a.Id) == ".trmbf") ?? throw Invalid();
        var mesh = Open(resources, resource);
        if (resource != target && mesh.Descriptor != target) throw Invalid();
        if (patch.Binding != mesh.Binding || patch.Edits is not { Length: <= 500000 }) throw Invalid();
        if (patch.Topology is { } topology) mesh = Rebuild(resources, mesh, topology);
        if (patch.Extensions is { } extensions)
        {
            if (extensions.Length is < 1 or > 128 || extensions.Any(op => op?.Kind != "joint")) throw Invalid();
            // Only the skin lookup comes from the proposed skeleton. Keep the source
            // buffer and binding for topology changes, including packed models.
            var skeleton = resources.SingleOrDefault(a => a.Id == patch.Rig) ?? throw Invalid();
            var extended = skeleton with { Bytes = ModelStructureDocument.Apply(skeleton.Bytes, skeleton.Id,
                JsonSerializer.Serialize(extensions, JsonSerializerOptions.Web), resources) };
            var bound = Open(resources.Select(a => a == skeleton ? extended : a).ToArray(),
                resource == skeleton ? extended : resource);
            if (bound.Bones.Length != mesh.Bones.Length + extensions.Length) throw Invalid();
            mesh = mesh with { Joints = bound.Joints };
        }
        var bytes = mesh.Resource.Bytes.ToArray();
        var seen = new HashSet<(int, int, int)>();
        foreach (var e in patch.Edits)
        {
            if (e is not { Length: >= 5 and <= 11 } || e.Any(x => !float.IsFinite(x))) throw Invalid();
            int Index(int i, int max) => e[i] >= 0 && e[i] < max && e[i] == MathF.Truncate(e[i]) ? (int)e[i] : throw Invalid();
            var shape = Index(0, mesh.Shapes.Length);
            var s = mesh.Shapes[shape];
            var vertex = Index(1, s.Count);
            var slot = Index(2, 21);
            if (slot == 12 || !seen.Add((shape, vertex, slot))) throw Invalid();
            void Put(int channel, int offset)
            {
                var f = s.Fields.SingleOrDefault(x => x.Slot == channel) ?? throw Invalid();
                if (e.Length != (slot == 8 ? 11 : f.Count + 3)) throw Invalid();
                for (var c = 0; c < f.Count; c++)
                    f.Write(bytes.AsSpan(s.Start + vertex * s.Stride + f.At + c * f.Size), e[offset + c]);
            }
            if (slot == 8)
            {
                if (e.Length != 11 || Math.Abs(e[7..].Sum() - 1) > 0.0001f) throw Invalid();
                for (var c = 0; c < 4; c++)
                {
                    if (e[c + 7] is < 0 or > 1 || mesh.Joints[Index(c + 3, mesh.Joints.Length)] < 0 && e[c + 7] > 0) throw Invalid();
                }
                Put(12, 7);
            }
            Put(slot, 3);
        }
        return resource == target ? bytes : mesh.Descriptor!.Bytes;
    }
}
