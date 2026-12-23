// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Text.Json;

namespace KM.Formats.Models;

public static partial class ModelGeometryDocument
{
    // Each new vertex inherits every channel (including uninterpreted ones) from a source vertex.
    private sealed record RebuildShape(int[] Sources, int[][] Parts, string[]? Materials = null);
    // A user can remove individual pending edits after staging. Check both halves again
    // during review and apply, including material ranges that move without resizing.
    public static void ValidatePair(IEnumerable<ModelTextureResource> assets, ModelTextureIntent intent,
        IEnumerable<ModelTextureIntent> pending)
    {
        if (intent.Kind != "geometry") return;
        var patch = JsonSerializer.Deserialize<Patch>(intent.Geometry!, JsonSerializerOptions.Web) ?? throw Invalid();
        if (patch.Extensions is { } extensions)
        {
            var skeleton = pending.SingleOrDefault(p => p.Model == intent.Model && p.Texture == patch.Rig);
            if (skeleton?.Structure is not { } structure) throw Invalid();
            var ops = JsonSerializer.Deserialize<ModelStructureDocument.Operation[]>(structure, JsonSerializerOptions.Web) ?? throw Invalid();
            var joints = ops.Where(op => op?.Kind == "joint").Take(extensions.Length);
            if (JsonSerializer.Serialize(joints) != JsonSerializer.Serialize(extensions)) throw Invalid();
        }
        if (Path.GetExtension(intent.Texture) == ".gfbmdl" || patch.Topology is not { } topology) return;
        var resources = assets.ToArray();
        var buffer = patch.Buffer ?? intent.Texture;
        var mesh = Open(resources, resources.Single(r => r.Id == buffer));
        if (topology.Length != mesh.Shapes.Length || mesh.Descriptor is null ||
            topology.Any(row => row != null && (row.Sources == null || row.Parts == null || row.Parts.Any(part => part == null)))) throw Invalid();
        if (patch.Buffer == null && !topology.Where((row, i) => row != null &&
            (row.Materials != null || row.Parts.Length != mesh.Shapes[i].Parts.Length ||
             row.Parts.Where((part, j) => part.Length != mesh.Shapes[i].Parts[j].Indices.Length).Any())).Any()) return;
        var mate = patch.Buffer == null ? mesh.Descriptor.Id : buffer;
        var other = pending.SingleOrDefault(p => p.Kind == "geometry" && p.Texture == mate && p.Model == intent.Model);
        // A split between adjacent faces or a material assignment can be descriptor-only.
        if (other == null && patch.Buffer != null && patch.Edits is { Length: 0 } &&
            topology.Select((row, i) => row == null ||
                (row.Sources.SequenceEqual(Enumerable.Range(0, mesh.Shapes[i].Count)) &&
                 row.Parts.SelectMany(p => p).SequenceEqual(mesh.Shapes[i].Parts.SelectMany(p => p.Indices)))).All(v => v)) return;
        var paired = other == null ? null : JsonSerializer.Deserialize<Patch>(other.Geometry!, JsonSerializerOptions.Web);
        if (paired == null || paired.Binding != patch.Binding || paired.Buffer != (patch.Buffer == null ? buffer : null)
            || JsonSerializer.Serialize(paired.Topology) != JsonSerializer.Serialize(topology))
            throw new InvalidDataException("Stage the matching mesh and index ranges together.");
    }

    private static Mesh Rebuild(ModelTextureResource[] resources, Mesh mesh, RebuildShape?[] topology)
    {
        if (topology.Length != mesh.Shapes.Length || mesh.Shapes.Select((s, i) =>
            (long)(topology[i]?.Sources?.Length ?? s.Count)).Sum() > 500000) throw Invalid();
        var data = new ModelBuffer(mesh.Resource.Bytes);
        var info = mesh.Descriptor is { } descriptor ? new ModelBuffer(descriptor.Bytes) : null;
        var meta = mesh.Descriptor?.Bytes.ToArray();
        var materials = mesh.Shapes.SelectMany(s => s.Parts).Select(p => p.Material).Concat(mesh.AvailableMaterials).ToHashSet(StringComparer.Ordinal);
        var shapes = info == null ? data.Tables(data.Root, 8, 256) : info.Tables(info.Root, 1, 128);
        var buffers = info == null ? shapes : data.Tables(data.Root, 1, 128);
        using var output = new MemoryStream();
        output.Write(mesh.Resource.Bytes);
        void Put(int at, int value)
        {
            if (at == 0) throw Invalid();
            BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(at), value);
        }
        void Vector(int table, int field, byte[] bytes, int width = 1)
        {
            var (start, length) = data.Vector(table, field, width, data.Length);
            if (bytes.Length > length * width)
            {
                var offset = data.Field(table, field);
                var end = checked(((int)output.Length + 3) & ~3);
                if (end + 4L + bytes.Length > 64 * 1024 * 1024) throw Invalid();
                output.SetLength(end + 4 + bytes.Length);
                Put(offset, end - offset);
                start = end + 4;
            }
            Put(start - 4, bytes.Length / width);
            bytes.CopyTo(output.GetBuffer(), start);
        }
        for (var i = 0; i < topology.Length; i++)
        {
            if (topology[i] is not { } edit) continue;
            var layout = mesh.Shapes[i];
            if (edit.Sources is not { Length: > 0 } || edit.Sources.Any(n => n < 0 || n >= layout.Count)
                || edit.Parts is not { Length: > 0 and <= 128 }
                || (edit.Materials == null ? edit.Parts.Length != layout.Parts.Length :
                    edit.Materials.Length != edit.Parts.Length || edit.Materials.Any(name => !materials.Contains(name)))
                || edit.Parts.Any(p => p is not { Length: > 0 and <= 3000000 } || p.Length % 3 != 0
                    || p.Any(v => v < 0 || v >= edit.Sources.Length))) throw Invalid();
            var shape = shapes[i];
            var width = info == null || Value(info, shape, 2) == 1 ? 2 : 4;
            if (width == 2 && edit.Sources.Length > 65536) throw Invalid();
            byte[] Indices(IEnumerable<int> indices)
            {
                var values = indices.ToArray();
                var result = new byte[checked(width * values.Length)];
                for (var j = 0; j < values.Length; j++)
                    if (width == 2) BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(j * 2), checked((ushort)values[j]));
                    else BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(j * 4), values[j]);
                return result;
            }
            var vertices = new byte[checked(layout.Stride * edit.Sources.Length)];
            for (var j = 0; j < edit.Sources.Length; j++)
                Array.Copy(mesh.Resource.Bytes, layout.Start + layout.Stride * edit.Sources[j], vertices, layout.Stride * j, layout.Stride);
            if (info == null)
            {
                Vector(shape, 2, vertices);
                var parts = data.Tables(shape, 0, 128);
                if (edit.Materials is not { } names)
                {
                    for (var j = 0; j < parts.Length; j++) Vector(parts[j], 1, Indices(edit.Parts[j]), 2);
                }
                else
                {
                    if (parts.Any(p => data.U16(p - data.I32(p)) > 8)) throw Invalid();
                    var namesByIndex = data.Tables(data.Root, 6, 256).Select(m => data.Text(m, 0)).ToArray();
                    var writer = new ModelTableBuilder(output.ToArray());
                    var slots = writer.Vector(shape, 0, names.Length);
                    for (var j = 0; j < names.Length; j++)
                    {
                        var index = Array.IndexOf(namesByIndex, names[j]);
                        if (index < 0 || Array.LastIndexOf(namesByIndex, names[j]) != index) throw Invalid();
                        var part = writer.Table(2, new Dictionary<int, byte[]> { [0] = ModelTableBuilder.Integer(index) });
                        writer.Pointer(slots[j], part);
                        writer.Blob(part, 1, Indices(edit.Parts[j]), edit.Parts[j].Length);
                    }
                    output.Position = 0;
                    output.Write(writer.Finish(data.Root));
                }
            }
            else
            {
                Vector(data.Tables(buffers[i], 1, 128).Single(), 0, vertices);
                Vector(data.Tables(buffers[i], 0, 16).Single(), 0, Indices(edit.Parts.SelectMany(p => p)));
                var parts = info.Tables(shape, 4, 128);
                var first = 0;
                if (edit.Materials is { } names)
                {
                    // Support the five-field material ranges with no extension data.
                    if (parts.Any(p => info.U16(p - info.I32(p)) > 14 || info.Field(p, 2) != 0 || info.Value(p, 4) != 0)) throw Invalid();
                    var writer = new ModelTableBuilder(meta!);
                    var slots = writer.Vector(shape, 4, names.Length);
                    for (var j = 0; j < names.Length; j++)
                    {
                        var part = writer.Table(5, new Dictionary<int, byte[]> {
                            [0] = ModelTableBuilder.Integer(edit.Parts[j].Length), [1] = ModelTableBuilder.Integer(first)
                        }, absent: new HashSet<int> { 2 });
                        writer.Pointer(slots[j], part);
                        writer.Text(part, 3, names[j]);
                        first += edit.Parts[j].Length;
                    }
                    meta = writer.Finish(info.Root);
                    continue;
                }
                for (var j = 0; j < parts.Length; j++)
                {
                    void Set(int field, int value)
                    {
                        if (value == Value(info, parts[j], field)) return;
                        var at = info.Field(parts[j], field);
                        if (at == 0) throw Invalid();
                        BinaryPrimitives.WriteInt32LittleEndian(meta.AsSpan(at), value);
                    }
                    Set(0, edit.Parts[j].Length);
                    Set(1, first);
                    first += edit.Parts[j].Length;
                }
            }
        }
        var encoded = mesh.Resource with { Bytes = output.ToArray() };
        var reopened = Open(resources.Select(r => r == mesh.Descriptor ? r with { Bytes = meta! } : r).ToArray(), encoded);
        for (var i = 0; i < topology.Length; i++)
        {
            var shape = reopened.Shapes[i];
            if (topology[i] is { } edit && (shape.Count != edit.Sources.Length ||
                shape.Parts.Length != edit.Parts.Length ||
                shape.Parts.Where((p, j) => !p.Indices.SequenceEqual(edit.Parts[j]) ||
                    edit.Materials != null && p.Material != edit.Materials[j]).Any())) throw Invalid();
        }
        return reopened;
    }
}
