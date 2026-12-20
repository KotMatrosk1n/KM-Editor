// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;

namespace KM.Formats.PLA;

public sealed partial class PlaFieldArchive
{
    // Model clips can add members to existing folders. The field editor still
    // requires an exact directory match. Keep every original index and identity.
    public bool PreservesModelDirectory(PlaFieldArchive original)
    {
        if (Count <= original.Count) return HasSameDirectory(original);
        if (I32(20) != original.I32(20) ||
            !entries.Keys.Take(original.Count).SequenceEqual(original.entries.Keys)) return false;
        for (var i = 0; i < I32(20); i++)
        {
            int folder = Offset(40 + i * 8), before = original.Offset(40 + i * 8);
            var n = original.I32(before + 8);
            if (U64(folder) != original.U64(before) || I32(folder + 8) < n ||
                I32(folder + 12) != original.I32(before + 12) ||
                !bytes.AsSpan(folder + 16, n * 16).SequenceEqual(original.bytes.AsSpan(before + 16, n * 16))) return false;
        }
        foreach (var (hash, entry) in original.entries)
        {
            var header = entries[hash].Header;
            if (I32(header) != original.I32(entry.Header) || I32(header + 12) != original.I32(entry.Header + 12)) return false;
        }
        return true;
    }

    public byte[] ComposeModel(IReadOnlyDictionary<string, byte[]> changes, PlaCompressionRuntime runtime)
    {
        var extra = changes.Keys.Where(path => !Contains(path)).Order(StringComparer.Ordinal).ToArray();
        if (extra.Length == 0) return Compose(changes, runtime);
        if (extra.Length > 16384 - Count || extra.Any(p => Path.GetExtension(p) is not (".tranm" or ".tracm" or ".traef")))
            throw new InvalidDataException("The model archive cannot accommodate these animation files.");
        var folders = Enumerable.Range(0, I32(20)).Select(i => Offset(40 + i * 8)).ToArray();
        var additions = extra.Select((path, i) =>
        {
            var split = path.LastIndexOf('/') + 1;
            var hash = Utf8PathHash.Compute(path.AsSpan(0, split));
            if (folders.Count(f => U64(f) == hash) != 1)
                throw new InvalidDataException("Animation files must use an existing model folder.");
            return (Folder: hash, Index: Count + i, Name: Utf8PathHash.Compute(path.AsSpan(split)));
        }).ToLookup(file => file.Folder);

        // Rebuild the prefix before the compressed data. Preserve shared payload
        // offsets and keep the existing members byte for byte until edited.
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        void Align() { while (output.Position % 16 != 0) writer.Write((byte)0); }
        int Position() => checked((int)output.Position);
        void Point(int at) => BinaryPrimitives.WriteInt64LittleEndian(output.GetBuffer().AsSpan(at), Position());
        output.Write(bytes, 0, 40 + 8 * folders.Length);
        BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(16), Count + extra.Length);
        Point(32);
        output.Write(bytes, Offset(32), Count * 8);
        foreach (var path in extra) writer.Write(HashPath(path));
        Align();
        for (var i = 0; i < folders.Length; i++)
        {
            Point(40 + i * 8);
            var folder = folders[i];
            var files = additions[U64(folder)];
            writer.Write(U64(folder));
            writer.Write(I32(folder + 8) + files.Count());
            output.Write(bytes, folder + 12, 4 + I32(folder + 8) * 16);
            foreach (var file in files)
            {
                writer.Write(file.Name);
                writer.Write(file.Index);
                writer.Write(I32(folder + 12));
            }
        }
        Point(24);
        var table = Position();
        var payload = entries.Values.Min(e => e.Offset);
        var shift = checked(((table + 24 * (Count + extra.Length) + 15) & ~15) - payload);
        if (payload < metadataEnd || bytes.Length + shift > PlaFlatBuffer.MaximumLength)
            throw new InvalidDataException("The model archive layout or size is unsupported.");
        foreach (var entry in entries.Values)
        {
            output.Write(bytes, entry.Header, 16);
            writer.Write((long)entry.Offset + shift);
        }
        foreach (var path in extra)
        {
            var data = changes[path];
            var packed = runtime.Compress(data);
            var offset = (output.Length + 15) & ~15L;
            offset = Math.Max(offset, (bytes.Length + shift + 15) & ~15L);
            if (offset + packed.Length > PlaFlatBuffer.MaximumLength)
                throw new InvalidDataException("The model archive exceeds the supported size limit.");
            writer.Write(I32(Offset(24)));
            writer.Write(data.Length);
            writer.Write(packed.Length);
            writer.Write(I32(Offset(24) + 12));
            writer.Write(offset);
            var resume = output.Position;
            output.Position = offset;
            output.Write(packed);
            output.Position = resume;
        }
        Align();
        output.Write(bytes, payload, bytes.Length - payload);
        var expanded = new PlaFieldArchive(output.ToArray());
        if (!expanded.PreservesModelDirectory(this) || extra.Any(p => !expanded.Read(p, runtime).AsSpan().SequenceEqual(changes[p])))
            throw new InvalidDataException("Animation archive verification failed.");
        return expanded.Compose(changes, runtime);
    }
}
