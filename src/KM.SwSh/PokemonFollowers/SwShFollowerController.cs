// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Text;
using KM.Formats.Models;

namespace KM.SwSh.PokemonFollowers;

// Only called for the two verified field controllers. Prepend new FlatBuffer tables
// and keep unmodified branches in place, including bicycle and camping.
internal sealed class SwShFollowerController(byte[] original)
{
    internal const string Motion = "fi0082_kmetoss01";
    internal const string Recall = "fi0083_kmerecall01";
    private const int Prefix = 65536;
    private readonly byte[] bytes = [.. new byte[Prefix], .. original];
    private readonly ModelBuffer model = new(original);
    private int head;
    private static readonly int[] StateRefs = [0, 2, 3, 4, 5, 6];

    internal byte[] Build(string filename, string recallFilename)
    {
        var root = model.Root;
        var layers = model.Table(root, 4);
        var all = model.Tables(layers, 0);
        var top = model.Table(all[0], 1);
        var field = model.Tables(Find(Walk(top), "free_move"), 5);
        var wait = Find(field, "fi_wait01_loop");
        var enterAction = Find(model.Tables(wait, 4), "action");
        var trigger = model.Tables(enterAction, 6).Single();
        // The stock controller only listens for actions while standing still.
        // Restrict overrides to free movement and its idle/weather animations.
        var interruptible = field.Where(x => model.Text(x, 0)?.Split('/')[^1] is
            "fi_wait01_loop" or "walk_run" or "fi_runstop01" or "turn" or "spin" or "squat" or
            "fi_runturn01_start" or "fi_runturn01_end" or "fi_runturn01" or
            "fi_idling01" or "fi_idling02" or "fi_idling03" or "fi_idling04" or "fi_idling05" or
            "fi0046_idling06_start" or "fi0047_idling06_loop").ToHashSet();
        var action = Find(field, "action");
        var states = model.Tables(action, 5);
        var entry = Find(states, "Entry");
        var whistle = Find(states, "fi0081_whistle01");
        var transitions = model.Tables(entry, 4);
        var template = transitions[^1];
        var condition = model.Tables(template, 6)[0];
        var motions = model.Table(root, 6);
        var list = model.Tables(motions, 0);
        (int Transition, int Interrupt, int FromWhistle, int State, int Asset) CreateAction(string key, int number, string file)
        {
            var path = Text(model.Text(action, 0) + "/" + key);
            var name = Text(key);

            // Use a separate action value. Never borrow the normal whistle trigger.
            var value = Clone(model.Table(condition, 3), [], scalar: (0, number));
            var predicate = Clone(condition, [0, 3], new() { [3] = value });
            var transition = Clone(template, [0, 6], new() { [0] = path, [6] = Vector([predicate]) });
            // A retained action number alone must never replay a completed throw.
            var requested = Vector([predicate, trigger]);
            var interrupt = Clone(enterAction, [0, 6], new() { [6] = requested });
            // Whistle is already inside action. Go directly to its sibling clip.
            var fromWhistle = Clone(enterAction, [0, 6], new() { [0] = path, [6] = requested });
            var animation = model.Table(whistle, 3);
            var reference = Clone(model.Table(animation, 1), [0], new() { [0] = name });
            var clip = Clone(animation, [1], new() { [1] = reference });
            var state = Clone(whistle, StateRefs, new() { [0] = path, [3] = clip });
            var asset = Clone(Find(list, "fi0081_whistle01"), [0, 1], new() { [0] = name, [1] = Text(file) });
            return (transition, interrupt, fromWhistle, state, asset);
        }
        var toss = CreateAction(Motion, 7, filename);
        var recall = CreateAction(Recall, 8, recallFilename);

        int Rebuild(int state)
        {
            if (state == entry) return Clone(entry, StateRefs, new() { [4] = Vector([toss.Transition, recall.Transition, .. transitions]) });
            if (state == whistle)
                return Clone(state, StateRefs, new() { [4] = Vector([toss.FromWhistle, recall.FromWhistle, .. model.Tables(state, 4)]) });
            if (interruptible.Contains(state))
                return Clone(state, StateRefs, new() { [4] = Vector([toss.Interrupt, recall.Interrupt, .. model.Tables(state, 4)]) });
            var children = model.Tables(state, 5);
            var updated = children.Select(Rebuild).ToList();
            if (state == action) updated.AddRange([toss.State, recall.State]);
            return children.SequenceEqual(updated) ? state : Clone(state, StateRefs, new() { [5] = Vector(updated) });
        }

        all[0] = Clone(all[0], [0, 1], new() { [1] = Rebuild(top) });
        var updatedLayers = Clone(layers, [0], new() { [0] = Vector(all) });
        var updatedMotions = Clone(motions, [0, 1], new() { [0] = Vector([.. list, toss.Asset, recall.Asset]) });
        var parameters = model.Table(root, 5);
        var values = model.Tables(parameters, 0).Select(x => model.Text(x, 0) == "fi_action_number"
            ? Clone(x, [0], scalar: (2, 8)) : x).ToArray();
        var updatedParameters = Clone(parameters, [0, 1, 2, 3], new() { [0] = Vector(values) });
        var header = Clone(root, [0, 1, 4, 5, 6], new() { [4] = updatedLayers, [5] = updatedParameters, [6] = updatedMotions });
        var start = Allocate(8);
        Put(start, header - start);
        return bytes[(Prefix + start)..];
    }

    private IEnumerable<int> Walk(int state)
    {
        yield return state;
        foreach (var child in model.Tables(state, 5).SelectMany(Walk)) yield return child;
    }

    private int Find(IEnumerable<int> items, string name) =>
        items.First(x => model.Text(x, 0)?.Split('/')[^1] == name);

    // Negative indices address new tables relative to the original buffer.
    private int Allocate(int size, int alignment = 0)
    {
        head = ((head - size - alignment) & ~7) + alignment;
        if (head < -Prefix) throw new InvalidDataException();
        return head;
    }

    private void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(Prefix + at), value);

    private int Text(string value)
    {
        var data = Encoding.UTF8.GetBytes(value);
        var at = Allocate(data.Length + 5);
        Put(at, data.Length);
        data.CopyTo(bytes, Prefix + at + 4);
        return at;
    }

    private int Vector(IReadOnlyList<int> items)
    {
        var at = Allocate(4 + 4 * items.Count);
        Put(at, items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var field = at + 4 + i * 4;
            Put(field, items[i] - field);
        }
        return at;
    }

    private int Clone(int table, int[] references, Dictionary<int, int>? overrides = null, (int Index, int Value)? scalar = null)
    {
        var layout = table - model.I32(table);
        var length = model.U16(layout + 2);
        var at = Allocate(length, table & 7);
        model.Slice(table, length).CopyTo(bytes.AsSpan(Prefix + at));
        Put(at, at - layout);
        foreach (var index in references)
        {
            var field = model.Field(table, index);
            if (field == 0) continue;
            var target = overrides != null && overrides.TryGetValue(index, out var replacement) ? replacement : model.Offset(field);
            var address = at + field - table;
            Put(address, target - address);
        }
        if (scalar is { } number) Put(at + model.Field(table, number.Index) - table, number.Value);
        return at;
    }
}
