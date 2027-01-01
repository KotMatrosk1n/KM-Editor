// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using KM.Formats.SwSh;
using KM.SwSh.Weatherman;

namespace KM.SwSh.Placement;

public static class SwShPlacementPack
{
    // Work on a private pack. Callers still review and guard the original files and
    // only emit the repaired layout as part of a real placement write.
    public static SwShGfPackFile Open(byte[] source, byte[] vanilla)
    {
        var current = SwShGfPackFile.Parse(source);
        if (source.AsSpan().SequenceEqual(vanilla) || !current.ContainsFileName("AreaNameHashTable.tbl"))
            return current;

        var native = SwShGfPackFile.Parse(vanilla);
        if (current.MergeMetadataIdentity != native.MergeMetadataIdentity)
            return current;

        var maps = new Dictionary<ulong, string>();
        foreach (var area in SwShAhtbFile.Parse(native.GetFileByName("AreaNameHashTable.tbl")).Entries)
            if (native.TryGetUniqueFileHash(area.Name + ".bin", out var hash))
                maps[hash] = area.Name + ".bin";

        var edits = new List<(ulong Hash, byte[] Data)>();
        var repaired = false;
        for (var i = 0; i < current.FileCount; i++)
        {
            if (current.HasSamePackedMember(i, native)) continue;
            var hash = current.AbsoluteHashes[i].HashFnv1aPathFull;
            var bytes = current.ReadFileByHash(hash, SwShPlacementZoneArchive.MaxMemberBytes);
            // An alternate serializer places the root immediately after the offset,
            // with its vtable following it. Never rebase an existing native edit.
            if (maps.TryGetValue(hash, out var name) && bytes.Length >= 8 && BinaryPrimitives.ReadInt32LittleEndian(bytes) == 4
                && BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)) < 0)
            {
                var original = native.ReadFileByHash(hash, SwShPlacementZoneArchive.MaxMemberBytes);
                var template = SwShWeathermanPlacement.GetNativeTemplate(name, bytes, original);
                if (SwShPlacementZoneArchive.TryRebuild(bytes, template, out var result))
                {
                    bytes = result;
                    repaired = true;
                }
            }
            edits.Add((hash, bytes));
        }

        if (!repaired) return current;
        foreach (var (hash, data) in edits)
            native.ReplaceFileByHash(hash, data);
        return native;
    }
}
