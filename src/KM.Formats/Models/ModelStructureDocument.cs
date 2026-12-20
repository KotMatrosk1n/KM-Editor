// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using static KM.Formats.Models.ModelTableBuilder;

namespace KM.Formats.Models;

/// <summary>Edits named resources while retaining the game's existing indices and references.</summary>
public static partial class ModelStructureDocument
{
    public sealed record Operation(string Kind, int Index, string? Name = null, int? Target = null,
        float[]? Offset = null, Dictionary<string, bool>? Switches = null, int? Start = null, int? End = null,
        string? Template = null, string? TemplateHash = null, string? ClipHash = null,
        Dictionary<string, string>? Parameters = null);
    private static InvalidDataException Invalid() => new("The model resource or its new settings are invalid.");
    private static string Name(string? name, IEnumerable<string> used)
    {
        if (name is not { Length: > 0 and <= 64 } || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')
            || used.Contains(name, StringComparer.OrdinalIgnoreCase)) throw Invalid();
        return name;
    }

    // Write the changed ancestors first. References to untouched branches point into
    // a single aligned copy of the source, including its original shared vtables.
    private sealed class Edit(ModelBuffer source)
    {
        public ModelTableBuilder Writer { get; } = new();
        private readonly List<(int At, int Target)> links = [];
        public int Copy(int table, int count, int[] references, params int[] replaced)
        {
            var vt = table - source.I32(table);
            var length = source.U16(vt);
            if (length > count * 2 + 4 || length < 4) throw Invalid();
            var header = Writer.Append(source.Slice(vt, length));
            var copy = Writer.Append(source.Slice(table, source.U16(vt + 2)));
            Writer.Int32(copy, copy - header);
            foreach (var i in references)
                if (!replaced.Contains(i) && source.Field(table, i) is var at && at != 0)
                    links.Add((Writer.Field(copy, i), source.Offset(at)));
            return copy;
        }
        public void Keep(int at, int target) => links.Add((at, target));
        public byte[] Finish(int root)
        {
            var start = Writer.Append(source.Slice(0, source.Length), 16);
            foreach (var (at, target) in links) Writer.Pointer(at, checked(start + target));
            return Writer.Finish(root);
        }
    }
    private static readonly int[] PackedReferences = [2,3,4,5,6,7,8,9,10,11];

    public static byte[] Apply(byte[] bytes, string path, string json, IEnumerable<ModelTextureResource>? assets)
    {
        var extension = Path.GetExtension(path);
        var edits = JsonSerializer.Deserialize<Operation[]>(json, JsonSerializerOptions.Web);
        if (edits is not { Length: > 0 and <= 128 } || edits.Any(e => e == null || (e.Index < 0 && !(e.Kind == "joint" && e.Index == -1)) || e.Switches?.Count > 256 ||
            e.Parameters != null && (e.Kind != "event" || e.Parameters.Count > 64) || e.ClipHash != null && e.Kind != "action")) throw Invalid();
        var resources = edits.Any(e => e.Kind == "event" || e.ClipHash != null) ? assets?.ToArray() ?? throw Invalid() : [];
        foreach (var group in edits.GroupBy(e => e.Kind))
        {
            var ops = group.ToArray();
            if (group.Key == "event")
            {
                var frames = Describe(resources).FirstOrDefault(x => x.Id == path)?.Frames ?? 0;
                if (frames == 0 || ops.Any(o => o.End > frames)) throw Invalid();
            }
            bytes = (group.Key, extension) switch
            {
                ("joint", ".gfbmdl" or ".trskl") => Joints(new(bytes), extension == ".gfbmdl", ops),
                ("action", ".gfbanmcfg" or ".tracr") => Actions(new(bytes), extension == ".gfbanmcfg", ops, resources, path),
                ("shader", ".gfbmdl" or ".trmtr") => Shaders(new(bytes), extension == ".gfbmdl", ops),
                ("event", ".gfbanm" or ".traef") => Events(new(bytes), extension == ".gfbanm", ops, resources, path),
                _ => throw Invalid()
            };
        }
        return bytes;
    }

    private static PreviewBone[] Bones(ModelBuffer d, bool packed) =>
        packed ? SwShPreviewRig.Read(d).Bones : PreviewRigReader.Skeleton(d);

    private static byte[] Joints(ModelBuffer d, bool packed, Operation[] ops)
    {
        int slot = packed ? 9 : 1;
        var bones = Bones(d, packed);
        var joints = packed ? SwShPreviewRig.Read(d).Skin : d.Tables(d.Root, 2, 512);
        if (bones.Length + ops.Length > 512 || joints.Length + ops.Length > 256) throw Invalid();
        var edit = new Edit(d);
        var w = edit.Writer;
        var root = packed ? edit.Copy(d.Root, 12, PackedReferences, 9) : edit.Copy(d.Root, 4, [1,2,3], 1, 2);
        int[] Extend(int field, int[] original)
        {
            var vector = w.Vector(root, field, original.Length + ops.Length);
            for (var i = 0; i < original.Length; i++) edit.Keep(vector[i], original[i]);
            return vector[original.Length..];
        }
        var nodes = Extend(slot, d.Tables(d.Root, slot, 512));
        var skin = packed ? [] : Extend(2, joints);
        var names = bones.Select(b => b.Name).ToList();
        var inverse = bones.Select(b => b.InverseBind).ToList();
        var one = Floats(1, 1, 1);
        var zero = Floats(0, 0, 0);
        for (var i = 0; i < ops.Length; i++)
        {
            var op = ops[i];
            var name = Name(op.Name, names);
            if (op.Index >= names.Count || op.Offset is not { Length: 3 } v || v.Any(x => !float.IsFinite(x) || Math.Abs(x) > 10000)) throw Invalid();
            names.Add(name);
            // A parent of -1 starts an independent tree in model space.
            float[] m = op.Index < 0
                ? [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
                : inverse[op.Index].ToArray();
            // A translated child has its parent's inverse bind followed by the inverse translation.
            m[12] -= v[0]; m[13] -= v[1]; m[14] -= v[2];
            inverse.Add(m);
            if (packed)
            {
                var node = w.Table(10, new Dictionary<int, byte[]> {
                    [1] = Integer(1), [2] = Integer(op.Index), [5] = one, [6] = zero, [7] = Floats(v), [8] = zero, [9] = zero
                }, new Dictionary<int,int> { [5]=12, [6]=12, [7]=12, [8]=12, [9]=12 }, new HashSet<int> {3,4});
                w.Pointer(nodes[i], node);
                w.Text(node, 0, name);
            }
            else
            {
                var node = w.Table(7, new Dictionary<int,byte[]> { [2]=zero, [3]=zero, [4]=Integer(op.Index), [5]=Integer(joints.Length + i) },
                    new Dictionary<int,int> { [2]=12, [3]=12 });
                w.Pointer(nodes[i], node);
                w.Text(node, 0, name);
                w.Reference(node, 1, w.Table(3, new Dictionary<int,byte[]> { [0]=one, [1]=zero, [2]=Floats(v) },
                    new Dictionary<int,int> { [0]=12, [1]=12, [2]=12 }));
                w.Vector(node, 6, 0);
                var joint = w.Table(3, new Dictionary<int,byte[]> { [1]=Integer(1) });
                w.Pointer(skin[i], joint);
                w.Reference(joint, 2, w.Table(4, Enumerable.Range(0,4).ToDictionary(k => k, k => Floats(m[(k*4)..(k*4+3)])),
                    new Dictionary<int,int> { [0]=12, [1]=12, [2]=12, [3]=12 }));
            }
        }
        var result = edit.Finish(root);
        var check = Bones(new(result), packed);
        if (!check.Select(b => b.Name).SequenceEqual(names) || check.Skip(bones.Length).Where((b, i) =>
            b.Parent != ops[i].Index || !b.Translation.SequenceEqual(ops[i].Offset!)).Any()) throw Invalid();
        return result;
    }
}
