// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace KM.ZA.Data;

internal sealed partial class ZaPokemonSpawnerDataDocument
{
    private const int ShowMapIconFieldIndex = 5;
    private static readonly int[] SpawnerOffsets = [0, 1, 2, 3, 4, 5];
    private static readonly int[] EncounterSlotOffsets = [0, 4, 8, 9, 10, 11];
    private readonly Dictionary<(int Group, int Spawner, int Slot), int> pendingMapIconTables = [];

    public bool TrySetSlotShowMapIcon(
        int groupIndex,
        int spawnerIndex,
        int slotIndex,
        int value,
        out string? error)
    {
        if (!TryGetSlot(groupIndex, spawnerIndex, slotIndex, out var slot, out error))
        {
            return false;
        }

        if (!slot.CanEditShowMapIcon || value is not (0 or 1))
        {
            error = "The map silhouette flag cannot be written safely for this slot.";
            return false;
        }

        if (slot.ShowMapIconPosition is { } position)
        {
            SetInt32(position, value);
        }
        else
        {
            var key = (groupIndex, spawnerIndex, slotIndex);
            if (value == slot.OriginalShowMapIcon)
            {
                pendingMapIconTables.Remove(key);
            }
            else
            {
                // An omitted flag or a shared slot table needs a private table for this path.
                pendingMapIconTables[key] = value;
            }
        }

        slot.ShowMapIcon = value;
        return true;
    }

    private static bool HasKnownMapIconLayout(
        ZaPokemonSpawnerFlatBufferReader reader,
        int table,
        int fieldCount)
    {
        var (_, vtableLength, objectLength) = reader.GetTableLayout(table);
        if (vtableLength > 4 + 2 * fieldCount || objectLength > ushort.MaxValue - 7)
        {
            return false;
        }

        Span<int> positions = stackalloc int[fieldCount];
        positions.Clear();
        for (var index = 0; index < positions.Length; index++)
        {
            if (reader.GetFieldPosition(table, index) is not { } position)
            {
                continue;
            }

            if (position < table + 4 || position % 4 != 0 || positions[..index].Contains(position))
            {
                return false;
            }

            positions[index] = position;
        }

        return true;
    }

    private byte[] WriteMapIconTables(byte[] source)
    {
        var prefix = new MapIconTablePrefix(source);
        var rootTable = prefix.Reader.GetRootTablePosition();
        var copiedRoot = prefix.CopyTable(rootTable, [0]);
        prefix.Link(0, copiedRoot);
        var groups = prefix.CopyVector(rootTable, copiedRoot, 0);

        foreach (var groupEdits in pendingMapIconTables.GroupBy(edit => edit.Key.Group))
        {
            var groupTable = prefix.Reader.GetTableVectorElement(groups.Source, groupEdits.Key)!.Value;
            var copiedGroup = prefix.CopyTable(groupTable, [0]);
            prefix.Link(groups.GetElementPosition(groupEdits.Key), copiedGroup);
            var spawners = prefix.CopyVector(groupTable, copiedGroup, 0);

            foreach (var spawnerEdits in groupEdits.GroupBy(edit => edit.Key.Spawner))
            {
                var spawnerTable = prefix.Reader.GetTableVectorElement(spawners.Source, spawnerEdits.Key)!.Value;
                var copiedSpawner = prefix.CopyTable(spawnerTable, SpawnerOffsets);
                prefix.Link(spawners.GetElementPosition(spawnerEdits.Key), copiedSpawner);
                var slots = prefix.CopyVector(spawnerTable, copiedSpawner, 5);

                foreach (var (key, value) in spawnerEdits)
                {
                    var slotTable = prefix.Reader.GetTableVectorElement(slots.Source, key.Slot)!.Value;
                    var copiedSlot = prefix.CopyTable(slotTable, EncounterSlotOffsets, value);
                    prefix.Link(slots.GetElementPosition(key.Slot), copiedSlot);
                }
            }
        }

        return prefix.Finish();
    }

    // FlatBuffer offsets point forward. Copy the edited path ahead of the original
    // bytes so its other references still lead to the original strings, tables and vectors.
    private sealed class MapIconTablePrefix(byte[] source)
    {
        private readonly List<byte> bytes = [0, 0, 0, 0];
        private readonly Dictionary<int, int> originalTargets = [];

        public ZaPokemonSpawnerFlatBufferReader Reader { get; } = new(source);

        public int CopyTable(int table, ReadOnlySpan<int> offsetFields, int? mapIcon = null)
        {
            var (vtable, vtableLength, objectLength) = Reader.GetTableLayout(table);
            var fieldEntry = 4 + 2 * ShowMapIconFieldIndex;
            var mapIconOffset = mapIcon is null ? null : Reader.GetFieldPosition(table, ShowMapIconFieldIndex) - table;
            var newField = mapIcon is not null && mapIconOffset is null;
            var newVtableLength = newField ? Math.Max(vtableLength, fieldEntry + 2) : vtableLength;
            var newObjectLength = newField ? Align(objectLength, 4) + 4 : objectLength;
            var copiedVtable = Allocate(newVtableLength, 2);
            var copiedTable = Allocate(newObjectLength, 4);
            source.AsSpan(vtable, vtableLength).CopyTo(SpanAt(copiedVtable, vtableLength));
            source.AsSpan(table, objectLength).CopyTo(SpanAt(copiedTable, objectLength));
            WriteInt(copiedTable, copiedTable - copiedVtable);

            if (newField)
            {
                mapIconOffset = Align(objectLength, 4);
                WriteUShort(copiedVtable, newVtableLength);
                WriteUShort(copiedVtable + 2, newObjectLength);
                WriteUShort(copiedVtable + fieldEntry, mapIconOffset.Value);
            }

            if (mapIcon is { } value)
            {
                WriteInt(copiedTable + mapIconOffset!.Value, value);
            }

            foreach (var field in offsetFields)
            {
                if (Reader.GetFieldPosition(table, field) is { } position)
                {
                    var relativeOffset = BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(position, 4));
                    if (relativeOffset != 0)
                    {
                        var target = checked(position + (int)relativeOffset);
                        if (target >= source.Length)
                        {
                            throw new InvalidDataException("A Pokémon spawner reference lies outside its data.");
                        }

                        originalTargets.Add(copiedTable + position - table, target);
                    }
                }
            }

            return copiedTable;
        }

        public CopiedVector CopyVector(int table, int copiedTable, int field)
        {
            var vector = Reader.GetTableVector(table, field)!.Value;
            var copy = Allocate(checked(4 + 4 * vector.Length), 4);
            WriteInt(copy, vector.Length);
            Link(copiedTable + Reader.GetFieldPosition(table, field)!.Value - table, copy);

            var result = new CopiedVector(vector, copy + 4);
            for (var index = 0; index < vector.Length; index++)
            {
                if (Reader.GetTableVectorElement(vector, index) is { } target)
                {
                    originalTargets.Add(result.GetElementPosition(index), target);
                }
            }

            return result;
        }

        public void Link(int position, int target)
        {
            originalTargets.Remove(position);
            WriteInt(position, target - position);
        }

        public byte[] Finish()
        {
            // Keep the source at its original alignment, including nested objects.
            var sourceStart = Allocate(0, 16);
            foreach (var (position, target) in originalTargets)
            {
                WriteInt(position, checked(sourceStart + target - position));
            }

            var result = new byte[checked(sourceStart + source.Length)];
            CollectionsMarshal.AsSpan(bytes).CopyTo(result);
            source.CopyTo(result, sourceStart);
            return result;
        }

        private int Allocate(int length, int alignment)
        {
            var previousLength = bytes.Count;
            var start = Align(previousLength, alignment);
            CollectionsMarshal.SetCount(bytes, checked(start + length));
            CollectionsMarshal.AsSpan(bytes)[previousLength..].Clear();
            return start;
        }

        private static int Align(int value, int alignment) =>
            checked(value + alignment - 1) & -alignment;

        private Span<byte> SpanAt(int position, int length) =>
            CollectionsMarshal.AsSpan(bytes).Slice(position, length);

        private void WriteInt(int position, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(SpanAt(position, 4), value);

        private void WriteUShort(int position, int value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(SpanAt(position, 2), checked((ushort)value));

        public readonly record struct CopiedVector(ZaPokemonSpawnerTableVector Source, int DataPosition)
        {
            public int GetElementPosition(int index) => checked(DataPosition + 4 * index);
        }
    }
}
