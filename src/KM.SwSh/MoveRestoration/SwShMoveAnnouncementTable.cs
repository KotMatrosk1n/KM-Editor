// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using KM.Formats.Models;
using KM.Formats.SwSh;

namespace KM.SwSh.MoveRestoration;

// Animated attacks look up the sequence stem in battle_wazamsg before
// displaying btl_attack. Without this lookup an attack can silently hit.
internal sealed class SwShMoveAnnouncementTable
{
    internal const string Path = "romfs/bin/battle/data_table/battle_wazamsg.prmb";
    private const int MaxRows = 4096;
    private readonly int[] nodes;
    private readonly int[] values;
    private readonly int schemas;
    private readonly (ulong Key, int Frames)[] rows;

    private SwShMoveAnnouncementTable(byte[] source)
    {
        var b = new ModelBuffer(source);
        nodes = b.Tables(b.Root, 0, 2 + 3 * MaxRows);
        values = b.Tables(b.Root, 1, 2 * MaxRows);
        schemas = b.Table(b.Root, 2);
        var types = b.Tables(b.Root, 2, 2);
        if (types.Length != 2 || Hash(types[0]) != 0xFAB8DC2112EAC683 || Hash(types[1]) != 0x3F43C3AD099BAC3F ||
            values.Length == 0 || values.Length % 2 != 0 || nodes.Length != 2 + 3 * (values.Length / 2))
            throw new InvalidDataException("Unexpected move announcement table layout.");

        rows = new (ulong, int)[values.Length / 2];
        CheckNode(0, -1, -1, 1, 1, 1, 1);
        CheckNode(1, 0, -1, -1, rows.Length, 2, 3);
        for (var i = 0; i < rows.Length; i++)
        {
            var n = 2 + 3 * i;
            CheckNode(n, 1, -1, 0, 2, n + 1, 1);
            CheckNode(n + 1, n, 2 * i, -1);
            CheckNode(n + 2, n, 2 * i + 1, -1);
            rows[i] = (Hash(Payload(2 * i, 4)), unchecked((int)b.Value(Payload(2 * i + 1, 1), 0)));
        }

        ulong Hash(int table) => b.Field(table, 0) is var at && at != 0
            ? BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(at, 8))
            : throw new InvalidDataException("Missing move announcement identifier.");

        int Payload(int index, byte kind)
        {
            var v = values[index];
            var tag = b.Field(v, 0);
            var data = b.Table(v, 1);
            if (tag == 0 || b.U8(tag) != kind || data == 0)
                throw new InvalidDataException("Unexpected move announcement value.");
            return data;
        }

        void CheckNode(int index, int parent, int value, int schema, int count = 0, int first = 0, int stride = 1)
        {
            var node = nodes[index];
            var (start, size) = b.Vector(node, 1, 4, MaxRows);
            if (size != count || unchecked((int)b.Value(node, 0)) != parent ||
                unchecked((int)b.Value(node, 2)) != value || unchecked((int)b.Value(node, 3)) != schema)
                throw new InvalidDataException("Invalid move announcement node.");
            for (var j = 0; j < size; j++)
                if (b.I32(start + 4 * j) != first + j * stride)
                    throw new InvalidDataException("Invalid move announcement index.");
        }
    }

    internal static byte[] Expand(byte[] source)
    {
        var table = new SwShMoveAnnouncementTable(source);
        var existing = table.rows.Select(row => row.Key).ToHashSet();
        var additions = new List<(ulong Key, int Frames)>();
        for (var id = SwShMoveRestoration.LastOriginalId + 1; id <= SwShMoveRestoration.LastId; id++)
        {
            var key = SwShGfPackFile.HashFnv1a64($"ew{id:D3}");
            if (existing.Add(key))
                additions.Add((key, 30)); // Standard reveal timing for a single attack.
        }
        if (additions.Count == 0)
            return source;
        if (table.rows.Length + additions.Count > MaxRows)
            throw new InvalidDataException("Too many move announcement rows.");

        // Reuse original objects by relative offset. This keeps unusual retail
        // timings, repeated keys and project overrides intact, in their order.
        var w = new ModelTableBuilder();
        var root = w.Table(3);
        var refs = w.Vector(root, 0, table.nodes.Length + 3 * additions.Count);
        var payloads = w.Vector(root, 1, table.values.Length + 2 * additions.Count);
        Node(1, 0, -1, -1, table.rows.Length + additions.Count, 2, 3);
        for (var i = 0; i < additions.Count; i++)
        {
            var n = table.nodes.Length + 3 * i;
            var v = table.values.Length + 2 * i;
            Node(n, 1, -1, 0, 2, n + 1, 1);
            Node(n + 1, n, v, -1);
            Node(n + 2, n, v + 1, -1);
            var key = Value(v, 4);
            // Align the 64-bit sequence identifier at offset eight.
            var vt = w.Append([6, 0, 16, 0, 8, 0]);
            var hash = w.Append(new byte[16], 8);
            w.Int32(hash, hash - vt);
            w.Write(hash + 8, BitConverter.GetBytes(additions[i].Key));
            w.Reference(key, 1, hash);
            var frames = Value(v + 1, 1);
            w.Reference(frames, 1, w.Table(1, new Dictionary<int, byte[]> { [0] = ModelTableBuilder.Integer(additions[i].Frames) }));
        }
        var offset = w.Append(source, 8);
        for (var i = 0; i < table.nodes.Length; i++)
            if (i != 1) w.Pointer(refs[i], offset + table.nodes[i]);
        for (var i = 0; i < table.values.Length; i++)
            w.Pointer(payloads[i], offset + table.values[i]);
        w.Reference(root, 2, offset + table.schemas);
        var result = w.Finish(root);
        if (!new SwShMoveAnnouncementTable(result).rows.SequenceEqual(table.rows.Concat(additions)))
            throw new InvalidDataException("Could not preserve move announcement timings.");
        return result;

        void Node(int index, int parent, int value, int schema, int count = 0, int first = 0, int stride = 1)
        {
            var node = w.Table(4, new Dictionary<int, byte[]>
            {
                [0] = ModelTableBuilder.Integer(parent),
                [2] = ModelTableBuilder.Integer(value),
                [3] = ModelTableBuilder.Integer(schema),
            });
            w.Pointer(refs[index], node);
            var children = w.Vector(node, 1, count);
            for (var i = 0; i < count; i++) w.Int32(children[i], first + i * stride);
        }

        int Value(int index, byte kind)
        {
            var value = w.Table(2, new Dictionary<int, byte[]> { [0] = [kind] });
            w.Pointer(payloads[index], value);
            return value;
        }
    }
}
