// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Kind = KM.Formats.SwSh.SwShPlacementZoneArchive.PlacementRawFieldKind;

namespace KM.Formats.SwSh;

public sealed partial record SwShPlacementZoneArchive
{
    public const int MaxMemberBytes = 8 * 1024 * 1024;

    public static bool TryRebuild(byte[] source, byte[] template, out byte[] result) =>
        new MapReplay(source, template.ToArray()).TryReplay(out result);

    private static void EnsurePlacementCapacity(ref byte[] output, int required)
    {
        if (required > MaxMemberBytes)
            throw new InvalidDataException("Rebuilt placement map is too large.");
        if (required > output.Length)
            Array.Resize(ref output, Math.Max(required, Math.Min(MaxMemberBytes, output.Length * 2)));
    }

    // Match logical fields by zone, vector slot and table field, never by the
    // rewritten offsets. Retain the entire member for unsupported structures.
    private sealed class MapReplay(byte[] input, byte[] original)
    {
        private byte[] output = original;
        private int used = original.Length;
        private int budget;
        private int end;
        private bool verify;

        private static readonly PlacementRawTableSpec Root = Schema("Map", [
            Kind.TableVector, Kind.ULong, Kind.String, Kind.String, Kind.Table,
            ..Enumerable.Repeat(Kind.Float, 19), Kind.Table, Kind.UInt, Kind.Float,
            Kind.UByte, Kind.UByte, Kind.UByte, Kind.UByte, Kind.Float, Kind.Float, Kind.UByte]);

        private static readonly PlacementRawTableSpec Zone = new("Zone", [
            new("Metadata", Kind.Table, 0, "Metadata"),
            ..PlacementRawCatalog.Vectors.Select(v => new PlacementRawFieldSpec(
                v.ObjectType, Kind.TableVector, v.ZoneFieldIndex, v.HolderTable))
        ]);
        private static readonly PlacementRawTableSpec Metadata = Schema("Metadata",
            Kind.Table, Kind.ULong, Kind.ULong, Kind.String, Kind.UInt, Kind.String, Kind.Float,
            Kind.ULong, Kind.ULong, Kind.ULong, Kind.UByte, Kind.UByte, Kind.ULong, Kind.UByte, Kind.UByte, Kind.Int);
        private static readonly PlacementRawTableSpec Parameters = Schema("Parameters", [
            ..Enumerable.Repeat(Kind.Float, 9), Kind.ULong, Kind.ULong, Kind.ULong]);
        private static readonly PlacementRawTableSpec Settings = Schema("Settings", Kind.UByte, Kind.Table, Kind.Float);
        private static readonly PlacementRawTableSpec Triple = Schema("Triple", Kind.Float, Kind.Float, Kind.Float);

        private static PlacementRawTableSpec Schema(string name, params Kind[] kinds) =>
            new(name, kinds.Select((kind, index) => new PlacementRawFieldSpec(name, kind, index)).ToArray());

        private static PlacementRawTableSpec Child(PlacementRawTableSpec table, PlacementRawFieldSpec field) =>
            (table.Name, field.FieldIndex) switch
            {
                ("Map", 0) => Zone,
                ("Map", 4) => Parameters,
                ("Map", 24) => Settings,
                ("Settings", 1) => Triple,
                ("Metadata", 0) => PlacementRawCatalog.Tables[PlacementRawCatalog.TransformTable],
                ("Zone", 0) => Metadata,
                _ => PlacementRawCatalog.Tables[field.TargetTable],
            };

        internal bool TryReplay(out byte[] result)
        {
            result = input;
            try
            {
                if (!Rebuild()) return false;
                result = output;
                return true;
            }
            catch (Exception ex) when (ex is InvalidDataException or OverflowException)
            {
                // Keep the supplied member intact. Its editor still validates it before use.
                return false;
            }
        }

        private bool Rebuild()
        {
            budget = input.Length;
            if (!Visit(0, 0, Root) || input.Length - end > 7 || input.AsSpan(end).ContainsAnyExcept((byte)0))
                return false;

            // A write to a shared native object could have affected a different
            // occurrence. Require a second, read-only comparison of the full graph.
            Array.Resize(ref output, used);
            verify = true;
            budget = input.Length;
            return Visit(0, 0, Root);
        }

        private bool Visit(int from, int to, PlacementRawTableSpec table, bool create = false)
        {
            if ((budget -= table.Fields.Count + 1) < 0) return false;
            var src = ReadUOffset(input, from);
            if (src <= from || !CheckTable(input, src, table, out var last)) return false;
            if (create)
            {
                if (verify) return false;
                var values = new List<RawScalarTableValue>();
                foreach (var spec in table.Fields)
                {
                    var offset = ReadTableFieldAbsoluteOffset(input, src, spec.FieldIndex);
                    if (offset != 0)
                        values.Add(IsRawScalarFieldKind(spec.Kind)
                            ? ReadRawScalarTableValue(input, spec, offset)
                            : new RawScalarTableValue(spec.FieldIndex, 4, new byte[4]));
                }
                var replacement = AppendRawScalarTable(ref output, table, values, ref used, grow: true);
                WriteUInt32(output, to, checked((uint)(replacement - to)));
            }
            var dst = ReadUOffset(output, to);
            if (dst <= to || !CheckTable(output, dst, table, out _)) return false;
            end = Math.Max(end, last);
            foreach (var field in table.Fields)
            {
                var a = ReadTableFieldAbsoluteOffset(input, src, field.FieldIndex);
                var b = ReadTableFieldAbsoluteOffset(output, dst, field.FieldIndex);
                if (a == 0 && b == 0) continue;
                if (IsRawScalarFieldKind(field.Kind))
                {
                    var length = GetRawScalarSize(field.Kind);
                    var value = Scalar(input, a, field, length);
                    if (value.SequenceEqual(Scalar(output, b, field, length))) continue;
                    if (verify) return false;
                    if (b == 0) return Visit(from, to, table, create: true);
                    // Some original tables use a narrower final field. Never
                    // allow an edit to span the end of the native object.
                    var vt = checked(dst - BinaryPrimitives.ReadInt32LittleEndian(output.AsSpan(dst)));
                    if (b - dst + length > BinaryPrimitives.ReadUInt16LittleEndian(output.AsSpan(vt + 2))) return false;
                    value.CopyTo(output.AsSpan(b, length));
                    continue;
                }
                if (a == 0 || b == 0) return false;
                if (field.Kind == Kind.Table)
                {
                    if (!Visit(a, b, Child(table, field), create)) return false;
                    continue;
                }
                var left = ReadUOffset(input, a);
                if (left <= a) return false;
                var count = ReadVectorLength(input, left);
                var width = field.Kind switch
                {
                    Kind.String => 1,
                    Kind.ULongVector => 8,
                    Kind.UIntVector or Kind.TableVector => 4,
                    _ => throw new InvalidDataException("Unsupported placement vector."),
                };
                var size = checked(count * width + (field.Kind == Kind.String ? 1 : 0));
                left += 4;
                EnsureRange(input, left, size);
                var right = create ? 0 : ReadUOffset(output, b);
                var replace = create || count != ReadVectorLength(output, right);
                if (replace)
                {
                    if (verify) return false;
                    right = used + GetPaddingLength(used + 4, Math.Max(width, 4));
                    used = checked(right + 4 + size);
                    EnsurePlacementCapacity(ref output, used);
                    WriteUInt32(output, b, checked((uint)(right - b)));
                    WriteUInt32(output, right, (uint)count);
                }
                right += 4;
                EnsureRange(output, right, size);
                end = Math.Max(end, left + size);
                if (field.Kind == Kind.TableVector)
                {
                    var child = Child(table, field);
                    for (var offset = 0; offset < size; offset += 4)
                        if (!Visit(left + offset, right + offset, child, replace)) return false;
                }
                else
                {
                    var data = input.AsSpan(left, size);
                    var target = output.AsSpan(right, size);
                    if (data.SequenceEqual(target)) continue;
                    if (verify || field.Kind == Kind.String && data[^1] != 0) return false;
                    data.CopyTo(target);
                }
            }
            return true;
        }

        private static ReadOnlySpan<byte> Scalar(byte[] data, int at, PlacementRawFieldSpec field, int length)
        {
            if (at != 0)
            {
                EnsureRange(data, at, length);
                return data.AsSpan(at, length);
            }
            ReadOnlySpan<byte> zero = [0, 0, 0, 0, 0, 0, 0, 0];
            if (field.DefaultValue.Length == 0) return zero[..length];
            return field.Kind switch
            {
                Kind.Bool => BitConverter.GetBytes(GetRawDefaultBool(field)),
                Kind.UByte => new byte[] { GetRawDefaultByte(field) },
                Kind.Int => BitConverter.GetBytes(GetRawDefaultInt32(field)),
                Kind.UInt => BitConverter.GetBytes(GetRawDefaultUInt32(field)),
                Kind.ULong => BitConverter.GetBytes(GetRawDefaultUInt64(field)),
                Kind.Float => BitConverter.GetBytes(GetRawDefaultSingle(field)),
                _ => throw new InvalidDataException("Unsupported placement scalar."),
            };
        }

        private bool CheckTable(byte[] data, int at, PlacementRawTableSpec table, out int last)
        {
            var vt = checked(at - BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)));
            EnsureRange(data, vt, 4);
            var size = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(vt));
            var length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(vt + 2));
            EnsureRange(data, vt, size);
            EnsureRange(data, at, length);
            last = Math.Max(vt + size, at + length);
            if (size < 4 || size % 2 != 0 || length < 4) return false;
            for (var i = 0; i < (size - 4) / 2; i++)
            {
                var offset = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(vt + 4 + 2 * i));
                if (offset == 0) continue;
                if (i >= table.Fields.Count || table.Fields[i].FieldIndex != i)
                {
                    // Leave native-only fields untouched. Never discard extra input fields.
                    if (data == input) return false;
                    continue;
                }
                var kind = table.Fields[i].Kind;
                var width = IsRawScalarFieldKind(kind) ? GetRawScalarSize(kind) : 4;
                if (data != input && table.Name == "PlacementZone_F08_ArrayEntry" && i == 5) width = 4;
                if (offset < 4 || offset > length - width) return false;
            }
            return true;
        }
    }
}
