// SPDX-License-Identifier: GPL-3.0-only
namespace KM.Formats.Models;

public static partial class ModelStructureDocument
{
    public sealed record Cue(string Name, string Detail, int Start, int End, EventParameter[] Parameters);
    public sealed record Program(string Material, string Shader, Dictionary<string, bool> Switches);
    public sealed record Resource(string Id, string[] Bones, string[] Actions, Program[] Programs, Cue[] Events, int Frames, string?[]? ClipHashes = null);

    public static IEnumerable<Resource> Describe(ModelTextureResource[] assets)
    {
        var byPath = assets.ToDictionary(a => a.Id, StringComparer.Ordinal);
        var times = new Dictionary<string,int>(StringComparer.Ordinal);
        static int Frames(ModelBuffer data) => checked((int)data.Value(data.Table(data.Root, 0), 1));
        foreach (var asset in assets.Where(a => Path.GetExtension(a.Id) == ".tracr"))
        {
            var d = new ModelBuffer(asset.Bytes);
            foreach (var track in Entries(d, false))
            {
                var res = d.Table(track, 3);
                if (res == 0 || d.Table(res, 2) is not > 0 || d.Table(res, 0) is not > 0
                    || d.Text(d.Table(res, 2), 0) is not { } cue || d.Text(d.Table(res, 0), 0) is not { } file
                    || !byPath.TryGetValue(TrinityPreviewReader.Resolve(asset.Id, file), out var clip)) continue;
                var path = TrinityPreviewReader.Resolve(asset.Id, cue);
                var count = Frames(new(clip.Bytes));
                times[path] = Math.Min(times.GetValueOrDefault(path, count), count);
            }
        }
        foreach (var asset in assets)
        {
            var ext = Path.GetExtension(asset.Id);
            if (ext is not (".trskl" or ".gfbmdl" or ".tracr" or ".gfbanmcfg" or ".gfbanm" or ".traef" or ".trmtr")) continue;
            var d = new ModelBuffer(asset.Bytes);
            var packed = ext.StartsWith(".gfb", StringComparison.Ordinal);
            var row = new Resource(asset.Id, [], [], [], [], 0);
            try
            {
                if (ext is ".trskl" or ".gfbmdl")
                    row = row with { Bones = Bones(d, packed).Select(b => b.Name).ToArray() };
                if (ext is ".gfbmdl" or ".trmtr")
                    row = row with { Programs = Programs(d, packed) };
                if (ext is ".gfbanmcfg" or ".tracr")
                {
                    var entries = Entries(d, packed);
                    row = row with
                    {
                        Actions = entries.Select(t => d.Text(t, 0) ?? "").ToArray(),
                        ClipHashes = entries.Select(t => ReadClip(d, t, packed, asset.Id, byPath)?.Hash).ToArray()
                    };
                }
                if (ext is ".gfbanm" or ".traef")
                {
                    var events = Cues(d, packed);
                    var frames = packed ? Frames(d) : times.GetValueOrDefault(asset.Id);
                    if (frames is < 1 or > 18000) continue;
                    row = row with { Events = events, Frames = frames };
                }
            }
            catch (InvalidDataException) { continue; }
            yield return row;
        }
    }

    private static int[] Entries(ModelBuffer d, bool packed)
    {
        var group = d.Table(d.Root, packed ? 6 : 0);
        return group == 0 ? [] : d.Tables(group, 0, 2048);
    }
    private static bool IsIdle(string name) => name.Contains("wait", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("idle", StringComparison.OrdinalIgnoreCase);
    private static bool MovesThroughScene(string name) =>
        new[] { "walk", "run", "dash", "stepin", "stepout", "jump" }.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase));

    private static byte[] Actions(ModelBuffer d, bool packed, Operation[] ops, ModelTextureResource[] assets, string path)
    {
        var byPath = assets.ToDictionary(a => a.Id, StringComparer.Ordinal);
        if (ops.Any(op => op.ClipHash != null)) _ = Copies(ops, path, d, packed, byPath);
        var entries = Entries(d, packed);
        var names = entries.Select(t => d.Text(t, 0) ?? throw Invalid()).ToList();
        // A route must not orphan the old animation or its companion event file.
        var backups = ops.Where(op => op.Target.HasValue && op.Target != op.Index).ToArray();
        if (entries.Length + ops.Length + backups.Length > 2048) throw Invalid();
        var edit = new Edit(d);
        var w = edit.Writer;
        var root = packed ? edit.Copy(d.Root, 7, [0,1,2,3,4,5,6], 6) : edit.Copy(d.Root, 1, [0], 0);
        var group = edit.Copy(d.Table(d.Root, packed ? 6 : 0), 2, [0,1], 0);
        w.Reference(root, packed ? 6 : 0, group);
        var slots = w.Vector(group, 0, entries.Length + ops.Length + backups.Length);
        var routes = new Dictionary<int, Operation>();
        for (int i = 0; i < ops.Length; i++)
        {
            var op = ops[i];
            if (op.Index >= entries.Length || op.Target is int target &&
                (target < 0 || target >= entries.Length || !routes.TryAdd(target, op))) throw Invalid();
            if (op.Target is int trigger && MovesThroughScene(names[op.Index]) && IsIdle(names[trigger]))
                throw new InvalidDataException("A moving animation cannot replace an idle loop. Choose a stationary action.");
            var name = Name(op.Name, names);
            names.Add(name);
            Write(entries.Length + i, op.Index, name, op);
        }
        foreach (var route in backups)
        {
            var original = Name("Original_" + route.Name, names);
            Write(names.Count, route.Target!.Value, original);
            names.Add(original);
        }
        for (var i = 0; i < entries.Length; i++)
            if (routes.TryGetValue(i, out var source)) Write(i, source.Index, names[i], source);
            else edit.Keep(slots[i], entries[i]);
        void Write(int index, int source, string name, Operation? op = null)
        {
            var from = entries[source];
            if (d.Field(from, packed ? 1 : 3) == 0) throw Invalid();
            var field = packed ? 1 : 3;
            var t = edit.Copy(from, packed ? 2 : 4, [field], op?.ClipHash != null ? [field] : []);
            w.Pointer(slots[index], t);
            w.Text(t, 0, name);
            if (op?.ClipHash == null) return;
            var clip = ReadClip(d, from, packed, path, byPath) ?? throw Invalid();
            if (packed) w.Text(t, field, ClipName(path, op, clip.Parts.Single()));
            else
            {
                var links = edit.Copy(d.Table(from, field), 4, []);
                w.Reference(t, field, links);
                foreach (var part in clip.Parts)
                {
                    var reference = edit.Copy(d.Table(d.Table(from, field), part.Field), 1, []);
                    w.Reference(links, part.Field, reference);
                    w.Text(reference, 0, ClipName(path, op, part));
                }
            }
        }
        var result = edit.Finish(root);
        var check = new ModelBuffer(result);
        var rows = Entries(check, packed);
        if (!rows.Select(t => check.Text(t, 0)).SequenceEqual(names)) throw Invalid();
        return result;
    }

    private static Cue[] Cues(ModelBuffer d, bool packed)
    {
        var group = packed ? d.Table(d.Root, 4) : d.Root;
        var field = packed ? 0 : 1;
        if (group == 0) return [];
        return d.Tables(group, 0, 1024).Select(t =>
        {
            var parameters = d.Tables(t, field + 3, 64).Select(p => ReadParameter(d, p)).OfType<EventParameter>().ToArray();
            return new Cue(d.Text(t, field) ?? throw Invalid(), Detail(parameters),
                checked((int)d.Value(t, field + 1)), checked((int)d.Value(t, field + 2)), parameters);
        }).ToArray();
    }
    private static byte[] Events(ModelBuffer d, bool packed, Operation[] ops, ModelTextureResource[] assets, string path)
    {
        var events = Cues(d, packed);
        var src = packed ? d.Table(d.Root, 4) : d.Root;
        var originals = src == 0 ? [] : d.Tables(src, 0, 1024);
        var templates = originals.Select((t,i) => (Data:d, Table:t, Cue:events[i])).ToList();
        var choices = new Lazy<HashSet<(string, EventParameter)>>(() => Choices(assets, packed));
        var rows = originals.Select((_,i) => (Source:i, Cue:events[i], Edits:(Dictionary<string,string>?)null)).ToList();
        var used = new HashSet<int>();
        foreach (var op in ops)
        {
            int source = op.Index;
            if (op.Template is { } file && file != path)
            {
                if (Path.GetExtension(file) != Path.GetExtension(path) || assets.SingleOrDefault(a => a.Id == file) is not { } asset ||
                    ModelTextureIntent.Hash(asset.Bytes) != op.TemplateHash) throw Invalid();
                var donor = new ModelBuffer(asset.Bytes);
                var cues = Cues(donor, packed);
                if (op.Index >= cues.Length) throw Invalid();
                var entry = donor.Tables(packed ? donor.Table(donor.Root, 4) : donor.Root, 0, 1024)[op.Index];
                source = templates.Count;
                templates.Add((donor, entry, cues[op.Index]));
            }
            else if (source >= originals.Length) throw Invalid();
            if (op.Target is int target && (target < 0 || target >= originals.Length || !used.Add(target))) throw Invalid();
            if (op.Start is not int start || op.End is not int end || start < 0 || end <= start || end > 18000) throw Invalid();
            var cue = ChangeParameters(templates[source].Cue, op.Parameters, choices) with { Start = start, End = end };
            if (op.Target is int slot) rows[slot] = (source, cue, op.Parameters);
            else rows.Add((source, cue, op.Parameters));
        }
        if (rows.Count > 1024) throw Invalid();
        var edit = new Edit(d);
        var w = edit.Writer;
        if (!packed && d.U16(d.Root - d.I32(d.Root)) > 6) throw Invalid();
        var root = packed ? src == 0 ? w.Table(5, absent: Enumerable.Range(0, 4).Where(i => d.Field(d.Root, i) == 0).ToHashSet())
            : edit.Copy(d.Root, 5, [0,1,2,3], 4) : w.Table(1);
        if (packed && src == 0)
        {
            if (d.U16(d.Root - d.I32(d.Root)) > 14) throw Invalid();
            for (var i = 0; i < 4; i++) if (d.Table(d.Root, i) is var child && child != 0) edit.Keep(w.Field(root, i), child);
        }
        var group = packed ? w.Table(1) : root;
        if (packed) w.Reference(root, 4, group);
        var cells = w.Vector(group, 0, rows.Count);
        var j = packed ? 0 : 1;
        var ordered = rows.OrderBy(r => r.Cue.Start).ToArray();
        for (var i = 0; i < ordered.Length; i++)
        {
            var (index, cue, changes) = ordered[i];
            var (data, template, _) = templates[index];
            if ((!packed && data.Field(template, 0) != 0) || data.U16(template - data.I32(template)) > 4 + (j + 4) * 2) throw Invalid();
            var t = w.Table(j + 4, absent: packed ? null : new HashSet<int> {0});
            w.Pointer(cells[i], t);
            w.Text(t, j, cue.Name);
            w.Int32(w.Field(t, j + 1), cue.Start);
            w.Int32(w.Field(t, j + 2), cue.End);
            WriteParameters(edit, data, data == d, template, t, j + 3, changes);
        }
        var result = edit.Finish(root);
        var check = Cues(new(result), packed);
        if (check.Length != ordered.Length) throw Invalid();
        for (var i = 0; i < check.Length; i++)
        {
            var expected = ordered[i].Cue;
            if (check[i] != (expected with { Parameters = check[i].Parameters }) ||
                !check[i].Parameters.SequenceEqual(expected.Parameters)) throw Invalid();
        }
        return result;
    }
}
