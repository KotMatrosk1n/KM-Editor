// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

namespace KM.ZA.Data;

internal sealed class ZaAiTableReader
{
    internal byte[] Bytes { get; }
    internal ZaAiTableReader(byte[] bytes) { if (bytes.Length is < 16 or > 32 * 1024 * 1024) throw Invalid(); Bytes = bytes; }
    internal int Int(int at) { if (at == 0) return 0; Range(at, 4); return BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(at)); }
    internal byte IntByte(int at) { if (at == 0) return 0; Range(at, 1); return Bytes[at]; }
    internal int Target(int at) { Range(at, 4); var n = BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan(at)); if (n < 4 || n > int.MaxValue) throw Invalid(); var target = checked(at + (int)n); Range(target, 4); return target; }
    internal int Field(int table, int index, int maximum)
    {
        Range(table, 4); var vt = checked(table - Int(table)); Range(vt, 4);
        var size = BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(vt));
        var objectSize = BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(vt + 2));
        if (size < 4 || size % 2 != 0 || size > maximum * 2 + 4 || objectSize < 4) throw Invalid();
        Range(vt, size); Range(table, objectSize);
        if (index * 2 + 4 >= size) return 0;
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(vt + index * 2 + 4));
        if (offset == 0) return 0;
        if (offset < 4 || offset >= objectSize) throw Invalid();
        return checked(table + offset);
    }
    internal int[] Vector(int field, int maximum)
    {
        if (field == 0) return [];
        var at = Target(field); var count = Int(at);
        if (count < 0 || count > maximum) throw Invalid(); Range(at + 4, checked(count * 4));
        return Enumerable.Range(0, count).Select(i => at + 4 + i * 4).ToArray();
    }
    internal int[] Tables(int field, int maximum) => Vector(field, maximum).Select(Target).ToArray();
    internal int[] Integers(int field) => Vector(field, 50000).Select(Int).ToArray();
    internal int[] Databases() => Tables(Field(Target(0), 0, 1), 50000);
    internal int[] DatabaseRows(int database) => Tables(Field(database, 0, 1), 50000);
    internal int[] Rows() => Databases().SelectMany(DatabaseRows).ToArray();
    internal string String(int field)
    {
        if (field == 0) return "";
        var at = Target(field); var count = Int(at);
        if (count < 0 || count > 4096) throw Invalid(); Range(at + 4, count + 1);
        if (Bytes[at + 4 + count] != 0) throw Invalid();
        return new UTF8Encoding(false, true).GetString(Bytes, at + 4, count);
    }
    private void Range(int at, int count) { if (at < 0 || count < 0 || at > Bytes.Length - count) throw Invalid(); }
    private static InvalidDataException Invalid() => new("The Z-A AI table contains an invalid field or offset.");
}
