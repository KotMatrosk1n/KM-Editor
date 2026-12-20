// SPDX-License-Identifier: GPL-3.0-only
namespace KM.Formats.Models;

public static partial class ModelStructureDocument
{
    private static int Shader(ModelBuffer d, int material, bool packed) =>
        packed ? material : d.Tables(material, 1, 32).FirstOrDefault();

    private static Program[] Programs(ModelBuffer d, bool packed) =>
        d.Tables(d.Root, packed ? 6 : 1, 256).Select(material =>
        {
            var settings = new Dictionary<string, bool>(StringComparer.Ordinal);
            var shader = Shader(d, material, packed);
            if (shader != 0)
                foreach (var entry in d.Tables(shader, packed ? 12 : 1, 256))
                {
                    var key = d.Text(entry, 0) ?? throw Invalid();
                    if (packed)
                    {
                        var value = d.Field(entry, 1);
                        if (value == 0 || d.U8(value) <= 1) settings.Add(key, value != 0 && d.U8(value) == 1);
                    }
                    else if (bool.TryParse(d.Text(entry, 1), out var flag)) settings.Add(key, flag);
                }
            var name = shader == 0 ? "" : d.Text(shader, packed ? 1 : 0) ?? "";
            // IkCharacter only renders bundled shader permutations. Keep the full
            // original program when cloning, including options the editor cannot expose.
            if (name == "IkCharacter") settings.Clear();
            return new Program(d.Text(material, 0) ?? throw Invalid(), name, settings);
        }).ToArray();

    private static byte[] Shaders(ModelBuffer d, bool packed, Operation[] ops)
    {
        int slot = packed ? 6 : 1;
        var materials = d.Tables(d.Root, slot, 256);
        var programs = Programs(d, packed);
        var names = programs.Select(p => p.Material).ToList();
        var changes = new Dictionary<int, Operation>();
        foreach (var op in ops)
        {
            if (op.Index >= materials.Length || op.Switches is null ||
                op.Switches.Keys.Any(key => !programs[op.Index].Switches.ContainsKey(key))) throw Invalid();
            var index = op.Index;
            if (op.Name is not null)
            {
                index = names.Count;
                names.Add(Name(op.Name, names));
            }
            else if (op.Switches.Count == 0) throw Invalid();
            if (!changes.TryAdd(index, op)) throw Invalid();
        }
        if (names.Count > 256) throw Invalid();
        var edit = new Edit(d);
        var w = edit.Writer;
        var root = packed ? edit.Copy(d.Root, 12, PackedReferences, slot) : edit.Copy(d.Root, 2, [], slot);
        var cells = w.Vector(root, slot, names.Count);
        for (int i = 0; i < materials.Length; i++)
            if (!changes.ContainsKey(i)) edit.Keep(cells[i], materials[i]);
        foreach (var (index, op) in changes)
        {
            var from = materials[op.Index];
            int[] links = packed ? [1,11,13,14,20] : Enumerable.Range(2,14).ToArray();
            if (packed && new[] { 2,15,17,18,19 }.Any(k => d.Field(from, k) != 0)) throw Invalid();
            var material = edit.Copy(from, packed ? 21 : 16, []);
            w.Pointer(cells[index], material);
            w.Text(material, 0, names[index]);
            var shader = Shader(d, from, packed);
            if (shader == 0) throw Invalid();
            var target = material;
            if (!packed)
            {
                var stages = d.Tables(from, 1, 32);
                var stageCells = w.Vector(material, 1, stages.Length);
                target = edit.Copy(shader, 2, [0], 1);
                w.Pointer(stageCells[0], target);
                for (var i = 1; i < stages.Length; i++) edit.Keep(stageCells[i], stages[i]);
            }
            var field = packed ? 12 : 1;
            var options = d.Tables(shader, field, 256);
            var slots = w.Vector(target, field, options.Length);
            for (var i = 0; i < slots.Length; i++)
            {
                var key = d.Text(options[i], 0) ?? throw Invalid();
                if (!op.Switches!.TryGetValue(key, out var flag)) { edit.Keep(slots[i], options[i]); continue; }
                var entry = w.Table(2);
                w.Pointer(slots[i], entry);
                w.Text(entry, 0, key);
                if (packed) w.Int32(w.Field(entry, 1), flag ? 1 : 0);
                else w.Text(entry, 1, flag ? "True" : "False");
            }
            // Numeric uniforms and texture bindings can be edited in place later. Give a
            // new material its own backing data so those edits cannot affect its source.
            var copy = op.Name == null ? 0 : w.Append(d.Slice(0, d.Length), 16);
            foreach (var link in links.Where(k => d.Field(from, k) != 0))
            {
                var at = w.Field(material, link);
                if (copy == 0) edit.Keep(at, d.Table(from, link));
                else w.Pointer(at, checked(copy + d.Table(from, link)));
            }
        }
        var result = edit.Finish(root);
        var check = Programs(new(result), packed);
        if (!check.Select(p => p.Material).SequenceEqual(names) || changes.Any(pair =>
            pair.Value.Switches!.Any(s => check[pair.Key].Switches[s.Key] != s.Value))) throw Invalid();
        return result;
    }
}
