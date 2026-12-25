// SPDX-License-Identifier: GPL-3.0-only

using Google.FlatBuffers;

namespace KM.ZA.Data;

// The retail follower scripts dispatch on species. Assign an independent, persistent
// tag to each placement instead. The four tags belong to species absent from Z-A.
// They are registered by the game but unused by other retail AI actions.
internal sealed class ZaFollowerActions
{
    internal const string Triggers = "param_ai/data/ai/template/action_template_16/action_template_16_array.bin";
    internal const string Actions = "param_ai/data/ai/template/action_template_1/action_template_1_array.bin";
    private const string Kakuna = "ゲノセクト";
    private const string Beedrill = "ケルディオ";
    private const string First = "ビリジオン";
    private const string Second = "メロエッタ";
    private const string Clone = "分身";
    private const string Follower = "暴走取り巻き";

    // Unused entries in the retail action registry. Keep the first slot's IDs
    // so existing selector edits become the initial values of both slots.
    private static readonly Dictionary<int, int> Selectors = new()
    {
        [17629] = 19041, [17536] = 19042,
        [22254] = 19043, [22255] = 19044, [22256] = 19045,
    };

    private static readonly Dictionary<int, int> Binacle = new()
    {
        [19050] = 19051,
        [19007] = 19052, [19008] = 19053, [19011] = 19054,
        [19135] = 19055, [19136] = 19056, [19137] = 19057,
    };

    public static bool IsSelector(int id) => id is 22312 or 22313 || Selectors.ContainsKey(id) || Selectors.ContainsValue(id);
    public static bool IsFirstBinacleSelector(int id) => id is 22254 or 22255 or 22256;

    private readonly ZaAiTableReader reader;
    private readonly FlatBufferBuilder builder;
    private readonly int[] databases;
    private readonly Dictionary<int, int> rows = [];

    private ZaFollowerActions(byte[] bytes, int idSlot)
    {
        reader = new(bytes);
        databases = reader.Databases();
        foreach (var database in databases)
        {
            foreach (var row in reader.DatabaseRows(database))
            {
                int id = reader.Int(reader.Field(row, idSlot, idSlot == 1 ? 5 : 12));
                if (!rows.TryAdd(id, row)) rows[id] = -1;
            }
        }

        // Build new parents in front of the untouched original buffer. Offsets in a
        // FlatBufferBuilder are relative to its end, so unchanged subtrees can be reused.
        builder = new FlatBufferBuilder(checked(bytes.Length + 16384)) { ForceDefaults = true };
        builder.Add(bytes);
    }

    private int Existing(int position) => checked(reader.Bytes.Length - position);

    private int Vector(IEnumerable<int> values)
    {
        var offsets = values.ToArray();
        builder.StartVector(4, offsets.Length, 4);
        for (var i = offsets.Length - 1; i >= 0; i--) builder.AddOffset(offsets[i]);
        return builder.EndVector().Value;
    }

    private int Table(params int[] offsets)
    {
        builder.StartTable(offsets.Length);
        for (var i = 0; i < offsets.Length; i++) builder.AddOffset(i, offsets[i], 0);
        return builder.EndTable();
    }

    private int Row(int id) => rows.TryGetValue(id, out var row) && row > 0
        ? row : throw Invalid(id);

    private static InvalidDataException Invalid(int id) =>
        new($"Rogue Mega supporter action {id} is missing, ambiguous or incompatible. Check the active AI and boss move tables.");

    // Only copy the path to a changed leaf. Other offsets still point at the
    // original strings, vectors and tables. Preserve scalar bits and absent fields.
    private int Copy(int table, int fields, int[] offsets, int boolean, params (int Slot, int Value)[] changes)
    {
        builder.StartTable(fields);
        for (int slot = 0; slot < fields; slot++)
        {
            var field = reader.Field(table, slot, fields);
            var change = Array.FindIndex(changes, item => item.Slot == slot);
            if (change < 0 && field == 0) continue;
            if (offsets.Contains(slot))
            {
                builder.AddOffset(slot, change >= 0 ? changes[change].Value : Existing(reader.Target(field)), 0);
            }
            else if (slot == boolean)
            {
                builder.AddBool(slot, reader.IntByte(field) != 0, false);
            }
            else
            {
                builder.AddInt(slot, change >= 0 ? changes[change].Value : reader.Int(field), 0);
            }
        }
        return builder.EndTable();
    }

    private byte[] Finish(Dictionary<int, int> changes, List<int> additions)
    {
        var groups = new List<int>();
        foreach (var database in databases)
        {
            var items = reader.DatabaseRows(database);
            groups.Add(items.Any(changes.ContainsKey)
                ? Table(Vector(items.Select(row => changes.GetValueOrDefault(row, Existing(row)))))
                : Existing(database));
        }
        foreach (var extra in additions) groups.Add(Table(Vector([extra])));
        builder.Finish(Table(Vector(groups)));
        return builder.SizedByteArray();
    }

    // Older or partial selector tables may still contain usable unrelated bosses.
    // Only require a complete set when planning an actual supporter edit.
    internal static byte[] PreviewSelectors(byte[] bytes)
    {
        try
        {
            return SplitSelectors(bytes);
        }
        catch (InvalidDataException)
        {
            return bytes;
        }
    }

    internal static byte[] SplitSelectors(byte[] bytes)
    {
        var doc = new ZaFollowerActions(bytes, 1);
        if (Selectors.Values.All(doc.rows.ContainsKey))
        {
            foreach (var id in Selectors.Values)
            {
                int row = doc.Row(id);
                if (doc.reader.Int(doc.reader.Field(row, 2, 5)) != 2 || doc.reader.Field(row, 4, 5) == 0)
                    throw Invalid(id);
            }
            return bytes;
        }
        var additions = new List<int>();
        foreach (var (id, replacement) in Selectors)
        {
            if (doc.rows.ContainsKey(replacement)) throw Invalid(replacement);
            int row = doc.Row(id);
            if (doc.reader.Int(doc.reader.Field(row, 2, 5)) != 2 || doc.reader.Field(row, 4, 5) == 0)
                throw Invalid(id);
            additions.Add(doc.Copy(row, 5, [], 3, (1, replacement)));
        }
        return doc.Finish([], additions);
    }

    private int[] Children(int table, int slot, int fields) =>
        reader.Tables(reader.Field(table, slot, fields), 128);

    private int Group(string tag)
    {
        int text = builder.CreateString(tag).Value;
        builder.StartTable(2);
        builder.AddOffset(0, text, 0);
        builder.AddBool(1, false, false);
        int tags = Vector([builder.EndTable()]);
        builder.StartTable(2);
        builder.AddInt(0, 6, 0);
        builder.AddOffset(1, tags, 0);
        return builder.EndTable();
    }

    private string Tag(int group)
    {
        var tags = Children(group, 1, 2);
        return tags.Length == 1 && reader.Int(reader.Field(group, 0, 2)) == 6
            ? (reader.IntByte(reader.Field(tags[0], 1, 2)) == 0 ? "" : "!") + reader.String(reader.Field(tags[0], 0, 2))
            : "";
    }

    private int Actors(int id, string original, string? tag, out bool installed)
    {
        var actors = Children(Row(id), 3, 12);
        if (actors.Length == 0) throw Invalid(id);
        var groups = Children(actors[0], 1, 4);
        var tags = groups.Select(Tag).ToArray();
        installed = tags.Contains(tag ?? Clone);
        if (!tags.Contains(Follower) || (tag is null ? !tags.Contains(original) : installed == tags.Contains(original)))
            throw Invalid(id);
        if (installed) return 0;
        var updated = groups.Select(Existing).ToList();
        if (tag == null) updated.Add(Group(Clone));
        else updated[Array.IndexOf(tags, original)] = Group(tag);
        var actor = Copy(actors[0], 4, [0, 1, 2, 3], -1, (1, Vector(updated)));
        return Vector(actors.Skip(1).Select(Existing).Prepend(actor));
    }

    private int Rewire(int id, bool triggers, int[] expected, bool installed)
    {
        var seen = new List<int>();
        int Change(int action)
        {
            int slot = triggers ? 0 : 1;
            int next = reader.Int(reader.Field(action, slot, triggers ? 2 : 3));
            if (!expected.Contains(next)) return Existing(action);
            seen.Add(next);
            if (installed) return Existing(action);
            int newId = Selectors.TryGetValue(next, out var selector) ? selector : Binacle[next];
            return triggers
                ? Copy(action, 2, [1], -1, (0, newId))
                : Copy(action, 3, [2], -1, (1, newId));
        }

        int Trigger(int trigger)
        {
            var updates = new List<(int, int)>();
            for (int slot = 2; slot <= 4; slot++)
            {
                int field = reader.Field(trigger, slot, 5);
                if (field != 0) updates.Add((slot, Change(reader.Target(field))));
            }
            return Copy(trigger, 5, [1, 2, 3, 4], -1, updates.ToArray());
        }

        int Data(int data)
        {
            if (triggers)
                return Copy(data, 2, [0, 1], -1, (1, Vector(Children(data, 1, 2).Select(Trigger))));
            var updates = new List<(int, int)>();
            for (int slot = 1; slot <= 6; slot++)
                if (reader.Field(data, slot, 7) != 0)
                    updates.Add((slot, Vector(Children(data, slot, 7).Select(Change))));
            return Copy(data, 7, [0, 1, 2, 3, 4, 5, 6], -1, updates.ToArray());
        }

        var result = Vector(Children(Row(id), 11, 12).Select(Data));
        if (!expected.Order().SequenceEqual(seen.Order())) throw Invalid(id);
        return result;
    }

    private int Template(int id, params (int Slot, int Value)[] changes) =>
        Copy(Row(id), 12, [2, 3, 4, 5, 6, 11], 1, changes);

    internal static byte[] Route(byte[] bytes, bool triggers)
    {
        var doc = new ZaFollowerActions(bytes, 10);
        var changes = new Dictionary<int, int>();
        var additions = new List<int>();
        bool installed = doc.rows.ContainsKey(triggers ? 19051 : 19052);
        void Assign(int id, string original, string? tag)
        {
            var actors = doc.Actors(id, original, tag, out var existing);
            if (installed != existing) throw Invalid(id);
            if (!installed) changes.Add(doc.Row(id), doc.Template(id, (3, actors)));
        }

        void Split(int id, params int[] children)
        {
            int clone = Binacle[id];
            if (installed)
            {
                Assign(clone, "カメテテ", Second);
                doc.Rewire(clone, triggers, children.Select(x => Selectors.TryGetValue(x, out int s) ? s : Binacle[x]).ToArray(), true);
            }
            else
            {
                if (doc.rows.ContainsKey(clone)) throw Invalid(clone);
                int actors = doc.Actors(id, "カメテテ", Second, out _);
                int data = doc.Rewire(id, triggers, children, false);
                additions.Add(doc.Template(id, (3, actors), (10, clone), (11, data)));
            }
            Assign(id, "カメテテ", First);
        }

        if (triggers)
        {
            foreach (int id in new[] { 18507, 18508 }) Assign(id, "コクーン", Kakuna);
            foreach (int id in new[] { 18515, 18516 }) Assign(id, "スピアー", Beedrill);
            // Keep the unrelated clone controllers off replacements of the same species.
            Assign(18310, "ジュペッタ", null);
            foreach (int id in new[] { 31093, 31094, 31095, 31096 }) Assign(id, "ダークライ", null);
            int data = doc.Rewire(18517, true, installed ? [19041, 19042] : [17629, 17536], installed);
            if (!installed) changes.Add(doc.Row(18517), doc.Template(18517, (11, data)));
            Split(19050, 19011, 19007, 19008);
        }
        else
        {
            Split(19007, 19135);
            Split(19008, 19135, 19136);
            Split(19011, 19135, 19136, 19137);
            Split(19135, 22255);
            Split(19136, 22254);
            Split(19137, 22256);
        }
        return installed ? bytes : doc.Finish(changes, additions);
    }

    // Only the second wave gets the heat trigger that normally reaches the
    // third move. Extend the first wave's regular pool after splitting the
    // controllers so its opening attack and the second wave stay unchanged.
    internal static byte[] EnableFirstBinacleThirdMove(byte[] bytes)
    {
        const int id = 19008;
        var doc = new ZaFollowerActions(bytes, 10);
        doc.Rewire(19137, false, [22256], true);
        var data = doc.Children(doc.Row(id), 11, 12);
        if (data.Length != 1) throw Invalid(id);
        var choices = doc.Children(data[0], 2, 7);
        var reader = doc.reader;
        bool Matches(int choice, int weight, int action, string target) =>
            reader.Int(reader.Field(choice, 0, 3)) == weight
            && reader.Int(reader.Field(choice, 1, 3)) == action
            && reader.String(reader.Field(choice, 2, 3)) == target;

        if (choices.Length != 6 || choices.Skip(3).Any(choice => !Matches(choice, 0, 0, "")))
            throw Invalid(id);
        if (Matches(choices[0], 33, 19135, "敵") && Matches(choices[1], 33, 19136, "敵")
            && Matches(choices[2], 34, 19137, "敵"))
            return bytes;
        if (!Matches(choices[0], 50, 19135, "敵") || !Matches(choices[1], 50, 19136, "敵")
            || !Matches(choices[2], 0, 0, ""))
            throw Invalid(id);

        var updated = choices.Select(doc.Existing).ToArray();
        updated[0] = doc.Copy(choices[0], 3, [2], -1, (0, 33));
        updated[1] = doc.Copy(choices[1], 3, [2], -1, (0, 33));
        updated[2] = doc.Copy(choices[0], 3, [2], -1, (0, 34), (1, 19137));
        int row = doc.Copy(data[0], 7, [0, 1, 2, 3, 4, 5, 6], -1, (2, doc.Vector(updated)));
        return doc.Finish(new() { [doc.Row(id)] = doc.Template(id, (11, doc.Vector([row]))) }, []);
    }

    internal static byte[] TagSpawners(byte[] bytes)
    {
        var reader = new ZaPokemonSpawnerFlatBufferReader(bytes);
        var builder = new FlatBufferBuilder(4096);
        var edits = new Dictionary<int, int>();
        var expected = new Dictionary<string, string>();
        foreach (var mode in new[] { "01", "sim", "rus" })
        {
            expected.Add($"spn_boss_0015_{mode}_follower01", Kakuna);
            expected.Add($"spn_boss_0015_{mode}_follower02", Beedrill);
            expected.Add($"spn_boss_0689_{mode}_follower01", First);
            expected.Add($"spn_boss_0689_{mode}_follower02", Second);
        }

        IEnumerable<int> Tables(int parent, int field)
        {
            var vector = reader.GetTableVector(parent, field) ?? throw Invalid(19050);
            for (int i = 0; i < vector.Length; i++)
                yield return reader.GetTableVectorElement(vector, i) ?? throw Invalid(19050);
        }

        var seen = new HashSet<string>();
        foreach (var db in Tables(reader.GetRootTablePosition(), 0))
        foreach (var row in Tables(db, 0))
        {
            string name = reader.GetString(row, 0) ?? "";
            if (!expected.TryGetValue(name, out var tag)) continue;
            var slots = Tables(row, 5).ToArray();
            if (!seen.Add(name) || slots.Length != 1 ||
                reader.GetString(slots[0], 0) != name.Replace("spn_", "ect_").Replace("_rus_", "_rush_"))
                throw new InvalidDataException($"Unexpected Rogue Mega follower placement {name}.");
            var vector = reader.GetStringVector(slots[0], 4) ?? throw Invalid(19050);
            var tags = Enumerable.Range(0, vector.Length)
                .Select(i => reader.GetStringVectorElement(vector, i) ?? throw Invalid(19050)).ToList();
            if (!tags.Contains(Follower)) throw Invalid(19050);
            if (tags.Contains(tag) && tags.Count(expected.ContainsValue) == 1 && !tags.Contains(Clone)) continue;
            if (tags.Contains(Clone) || tags.Any(expected.ContainsValue))
                throw new InvalidDataException($"Conflicting Rogue Mega follower tags on {name}.");
            tags.Insert(0, tag);
            var strings = tags.Select(t => builder.CreateString(t)).ToArray();
            int position = reader.GetInt32(slots[0], 4).Position ?? throw Invalid(19050);
            builder.StartVector(4, strings.Length, 4);
            for (int i = strings.Length - 1; i >= 0; i--) builder.AddOffset(strings[i].Value);
            edits.Add(position, builder.EndVector().Value);
        }
        if (seen.Count != expected.Count) throw new InvalidDataException("Missing Rogue Mega supporter spawner.");
        if (edits.Count == 0) return bytes;
        if (edits.Count != expected.Count)
            throw new InvalidDataException("Only some Rogue Mega supporter spawners have slot tags. Check for incomplete mods.");
        builder.Finish(edits.Values.First());
        var extra = builder.SizedByteArray();
        var result = new byte[checked(bytes.Length + extra.Length)];
        bytes.CopyTo(result, 0);
        extra.CopyTo(result, bytes.Length);
        foreach (var (position, offset) in edits)
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(position), result.Length - offset - position);
        return result;
    }
}
