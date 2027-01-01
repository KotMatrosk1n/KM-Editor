// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Formats.SwSh;
using KM.SwSh.Placement;

namespace KM.SwSh.PokemonFollowers;

internal static class SwShFollowerPlacement
{
    internal const string Path = "romfs/bin/archive/field/resident/placement.gfpak";
    private const int Limit = 16 * 1024 * 1024;
    private const ulong NonField = 0x5F73FB75361FFCB8;
    private const string DonorHash = "85E24A0480C8322554BE7B32D090C593527F04A6AB1178F8FF7E446A305E2FE5";
    private const int DonorSize = 3776, Empty = 0x1D8, Holder = 0x1E4, Identity = 0x4C8;
    private static int Read(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    private static int Target(byte[] b, int at) => checked(at + Read(b, at));
    private static ulong Hash(byte[] b, int at) => BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(at));
    private static void Put(byte[] b, int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), value);
    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Unsupported follower placement.");
    }

    private static int Field(byte[] b, int table, int index)
    {
        int Short(int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));
        var vt = checked(table - Read(b, table));
        var offset = 4 + 2 * index;
        Require(offset < Short(vt) && Short(vt + offset) != 0);
        return checked(table + Short(vt + offset));
    }

    private static int Entry(byte[] b, int vector, int index)
    {
        Require(index >= 0 && index < Read(b, vector));
        return Target(b, checked(vector + 4 + 4 * index));
    }

    private static int Zone(byte[] b, int index) => Entry(b, Target(b, Field(b, Target(b, 0), 0)), index);
    private static int Slots(byte[] b, int zone) => Field(b, Zone(b, zone), 26);

    private static int IdentityAt(byte[] b, int zone)
    {
        var entries = Target(b, Slots(b, zone));
        for (var i = 0; i < Read(b, entries); i++)
        {
            var holder = Entry(b, entries, i);
            var spawner = Target(b, Field(b, holder, 0));
            var transform = Target(b, Field(b, spawner, 0));
            if (b.AsSpan(spawner, transform - spawner).IndexOf("turearuki"u8) < 0) continue;
            var identity = Field(b, transform, 9);
            Require(Field(b, transform, 10) == identity + 8 && Hash(b, identity) == Hash(b, identity + 8));
            return identity;
        }
        throw new InvalidDataException("Missing DLC follower.");
    }

    private static void Identify(byte[] data, int at, ulong id)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), id);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at + 8), id);
    }

    // The donor is centered on an island interior. Routes use absolute world
    // positions, so the original 10,000-unit spawn and vanish circles miss them.
    private static void SetRadii(byte[] data, float radius)
    {
        foreach (var at in new[] { 0x228, 0x234 })
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), radius);
    }

    // Other placement editors may append tables. The donor is a self-contained
    // FlatBuffer so its shared vtables and weather rows never reference those tables.
    internal static bool HasFollowerTail(byte[] b)
    {
        if (b.Length < DonorSize) return false;
        var tail = b.AsSpan(^DonorSize..).ToArray();
        Identify(tail, Identity, 0xEDF694EF3D47B1F0);
        SetRadii(tail, 10000);
        return Convert.ToHexString(SHA256.HashData(tail)) == DonorHash;
    }

    internal static FollowerChange Inspect(FollowerFile file, bool? requested)
    {
        var baseline = SwShGfPackFile.Parse(file.Vanilla);
        var pack = SwShPlacementPack.Open(file.Source, file.Vanilla);
        Require(baseline.MergeMetadataIdentity == pack.MergeMetadataIdentity);
        var template = baseline.GetFileByName("a_wr0201_i0201.bin");
        Require(Convert.ToHexString(SHA256.HashData(template)) == DonorHash);
        SetRadii(template, 500000);
        Require(baseline.TryGetUniqueFileHash("a_wr0101.bin", out var wild));
        bool? enabled = null;
        var clean = true;
        var count = 0;
        foreach (var entry in baseline.AbsoluteHashes)
        {
            var key = entry.HashFnv1aPathFull;
            var original = baseline.ReadFileByHash(key, Limit);
            var current = pack.ReadFileByHash(key, Limit);
            if (key == NonField || original.AsSpan().StartsWith("AHTB"u8))
            {
                clean &= current.AsSpan().SequenceEqual(original);
                continue;
            }
            count++;
            var id = SwShGfPackFile.HashFnv1a64($"km_party_lead_{key:x16}");
            var dlc = original.AsSpan().IndexOf("turearuki"u8) >= 0;
            var zones = Read(original, Target(original, Field(original, Target(original, 0), 0)));
            bool installed;
            byte[] result;
            if (dlc)
            {
                // Keep the native spawner, but detach it from the story vanish flag.
                var zone = zones > 1 ? 16 : 0;
                var before = Hash(original, IdentityAt(original, zone));
                var at = IdentityAt(current, zone);
                installed = Hash(current, at) == id;
                Require(installed || Hash(current, at) == before);
                result = current.ToArray();
                if (requested.HasValue) Identify(result, at, requested.Value ? id : before);
            }
            else
            {
                // Route and town zones stream independently. The Wild Area has
                // one persistent onload zone, just like the two DLC islands.
                int[] targets = key == wild ? [18] : Enumerable.Range(0, zones)
                    .Where(i => !IsDoor(original, i)).ToArray();
                Require(targets.Length > 0);
                if (requested == false) Array.Reverse(targets);
                result = current;
                installed = false;
                foreach (var zone in targets)
                {
                    var donor = template.ToArray();
                    Identify(donor, Identity, zone == 0 ? id : SwShGfPackFile.HashFnv1a64($"km_party_lead_{key:x16}_{zone}"));
                    result = ChangeZone(original, result, zone, donor, requested, out installed);
                    enabled ??= installed;
                    Require(enabled == installed);
                }
            }
            enabled ??= installed;
            Require(enabled == installed);
            clean &= result.AsSpan().SequenceEqual(original);
            if (!result.AsSpan().SequenceEqual(current)) pack.ReplaceFileByHash(key, result);
        }
        Require(count == 249);
        return new(file, enabled == true, requested is null || requested == enabled ? file.Source
            : clean ? file.Vanilla : pack.Write());
    }

    private static bool IsDoor(byte[] b, int zone)
    {
        var metadata = Target(b, Field(b, Zone(b, zone), 0));
        var key = Hash(b, Field(b, metadata, 1));
        return key == SwShGfPackFile.HashFnv1a64("z_dummydoor_t0201")
            || key == SwShGfPackFile.HashFnv1a64("z_dummydoor_t0301")
            || key == SwShGfPackFile.HashFnv1a64("z_dummydoor_t0501")
            || key == SwShGfPackFile.HashFnv1a64("z_loaddoor_c0101");
    }

    // Edited maps may end between alignment boundaries. Mark our padding so
    // removal never has to guess how many trailing zeroes belong to the map.
    private static bool HasPaddingMarker(ReadOnlySpan<byte> data) =>
        data.Length >= 8 && data[^8..^1].SequenceEqual("KMFPAD1"u8);

    private static byte[] ChangeZone(byte[] original, byte[] current, int zone, byte[] donor, bool? requested, out bool installed)
    {
        var slot = Slots(current, zone);
        var next = Field(current, Zone(current, zone), 27);
        var vector = Target(current, slot);
        var count = Read(original, Target(original, Slots(original, zone)));
        installed = Read(current, vector) == count + 1;
        if (installed)
        {
            var start = Entry(current, vector, count) - Holder;
            Require(start >= original.Length && Target(current, next) == start + Empty
                && current.AsSpan(start, donor.Length).SequenceEqual(donor));
            if (requested != false) return current;
            // Leave later user tables at their original offsets if any were appended.
            var end = start;
            if (HasPaddingMarker(current.AsSpan(0, start)))
            {
                var padding = current[start - 1];
                end -= 8 + padding;
                Require(padding < 8 && end >= original.Length && !current.AsSpan(end, padding).ContainsAnyExcept((byte)0));
            }
            var result = start + donor.Length == current.Length ? current[..end] : current.ToArray();
            for (var i = count; i > 0; i--)
                Put(result, vector + 4 * (i + 1), Read(current, vector + 4 * i) - 4);
            Put(result, vector + 4, count);
            Put(result, vector, 0);
            Put(result, slot, vector + 4 - slot);
            Put(result, next, vector - next);
            return result;
        }

        // Reuse the adjacent empty vector's length word. This adds one pointer
        // without shifting any existing table or changing any old object index.
        Require(Read(current, vector) == count && Target(current, next) == vector - 4 && Read(current, vector - 4) == 0);
        if (requested != true) return current;
        var existing = current.AsSpan().IndexOf(donor);
        var append = existing;
        var output = current.ToArray();
        if (existing < 0)
        {
            var padding = -current.Length & 7;
            var mark = padding != 0 || HasPaddingMarker(current);
            append = checked(current.Length + padding + (mark ? 8 : 0));
            Array.Resize(ref output, checked(append + donor.Length));
            if (mark)
            {
                "KMFPAD1"u8.CopyTo(output.AsSpan(append - 8));
                output[append - 1] = (byte)padding;
            }
            donor.CopyTo(output, append);
        }
        Put(output, next, append + Empty - next);
        Put(output, slot, vector - 4 - slot);
        Put(output, vector - 4, count + 1);
        for (var i = 0; i < count; i++)
            Put(output, vector + 4 * i, Read(current, vector + 4 * (i + 1)) + 4);
        Put(output, vector + 4 * count, append + Holder - vector - 4 * count);
        return output;
    }
}
