// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Formats.SwSh;
using KM.SwSh.Placement;

namespace KM.SwSh.Weatherman;

internal static class SwShWeathermanPlacement
{
    internal const string Path = "romfs/bin/archive/field/resident/placement.gfpak";
    private const string Area = "a_wr0101.bin";
    private const int ZoneEntries = 276;
    private const int ZoneCount = 19;
    private const int Insert = ZoneEntries + 4 * ZoneCount;
    private const int ZoneSize = 116;
    private const int ActorSize = 224;
    private const int NpcField = 68;
    private const int Clearance = 200;

    private sealed record Gate(int Zone, int Count, string Name, SwShPlacementTransform Position)
    {
        public int Entry => ZoneEntries + 4 * Zone;
        public int Size => ZoneSize + 4 * (Count + 2) + ActorSize;
        public ulong Hash => SwShGfPackFile.HashFnv1a64(Name);
    }

    private static readonly Gate Motostoke = new(4, 9, SwShWeathermanScript.Actor, new(39020, 1936, 85693, -15));
    private static readonly Gate Hammerlocke = new(15, 7, SwShWeathermanScript.HammerlockeActor, new(54650, 3338, 19935, 15));

    private static Gate[] Gates(string location) => location switch
    {
        "off" => [],
        "motostoke" => [Motostoke],
        "hammerlocke" => [Hammerlocke],
        "both" => [Motostoke, Hammerlocke],
        _ => throw new InvalidDataException("Unknown Weatherman location.")
    };

    private static int Read(byte[] data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
    private static int Target(byte[] data, int at) => at + Read(data, at);
    private static void Put(byte[] data, int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), value);

    private const string WildAreaHash = "D1927D86DD60732690016259651C4BEE861521CA419F7D4B87CEA8B9BB35788F";

    // A whole-map rewrite can include an existing installation. Use the same
    // gate blocks as a template so its exact install and removal checks still apply.
    internal static byte[] GetNativeTemplate(string name, byte[] source, byte[] original)
    {
        if (name != Area || Convert.ToHexString(SHA256.HashData(original)) != WildAreaHash)
            return original;

        // Hashes only select a candidate layout. The bounded replay must match
        // every field and ReadChange still verifies the entire installation.
        var gates = Gates("both").Where(g => source.AsSpan().IndexOf(BitConverter.GetBytes(g.Hash)) >= 0).ToArray();
        return gates.Length == 0 ? original : Add(original, original, gates);
    }

    internal static WeatherChange ReadChange(WeatherFile file, string? requested, out string location)
    {
        var baseline = SwShGfPackFile.Parse(file.Vanilla);
        var original = baseline.GetFileByName(Area);
        if (Convert.ToHexString(SHA256.HashData(original)) != WildAreaHash)
            throw new InvalidDataException("Unsupported Wild Area placement layout.");
        var pack = file.Source == file.Vanilla ? baseline : SwShPlacementPack.Open(file.Source, file.Vanilla);
        var current = pack == baseline ? original : pack.GetFileByName(Area);

        // Shaking Trees and Placement append tables to the end of this member.
        // Only our gate blocks shift zone zero, which never gets a replacement vector.
        if (current.Length < original.Length)
            throw new InvalidDataException("Truncated Wild Area placement.");
        var size = checked(Read(current, ZoneEntries) - Read(original, ZoneEntries));
        if (size < 0 || size > current.Length - original.Length)
            throw new InvalidDataException("Invalid Wild Area placement displacement.");
        location = size == 0 ? "off" : size == Motostoke.Size ? "motostoke"
            : size == Hammerlocke.Size ? "hammerlocke" : size == Motostoke.Size + Hammerlocke.Size ? "both"
            : throw new InvalidDataException("Incompatible Wild Area placement size.");

        // Strip only our inserted blocks. Verify the reconstructed installation
        // byte for byte, including every pointer that crosses the insertion.
        var off = current;
        var installed = size == 0 ? null : file.Source;
        var clean = size == 0 ? file.Source : null;
        if (size != 0)
        {
            off = [.. current.AsSpan(0, Insert), .. current.AsSpan(Insert + size)];
            Put(off, 204, Read(original, 204));
            Put(off, 216, Read(original, 216));
            original.AsSpan(ZoneEntries, Insert - ZoneEntries).CopyTo(off.AsSpan(ZoneEntries));
            if (!current.AsSpan().SequenceEqual(Add(original, off, Gates(location))))
                throw new InvalidDataException("The Weatherman placement has been edited.");

            // GFPAK writes append a new member. Reuse the original archive for a
            // move or removal only when our installation accounts for every byte.
            if (requested is not null && requested != location && off.AsSpan().SequenceEqual(original))
            {
                baseline.SetFileByName(Area, current);
                if (file.Source.AsSpan().SequenceEqual(baseline.Write()))
                    pack = baseline;
            }
            if (requested == "off")
            {
                if (pack == baseline) return new(file, file.Vanilla, installed);
                pack.SetFileByName(Area, off);
                clean = pack.Write();
            }
        }
        else if (Read(current, 204) != Read(original, 204) || Read(current, 216) != Read(original, 216)
            || !current.AsSpan(ZoneEntries, Insert - ZoneEntries).SequenceEqual(original.AsSpan(ZoneEntries, Insert - ZoneEntries)))
            throw new InvalidDataException("Wild Area references changed.");

        if (requested is null or "off")
        {
            if (size == 0 && current.Length != original.Length)
                ReadZones(current, original.Length);
            return new(file, clean, installed);
        }

        var gates = Gates(requested);
        CheckSpace(ReadZones(off, original.Length), gates);
        if (location == requested) return new(file, clean, installed);
        pack.SetFileByName(Area, Add(original, off, gates));
        return new(file, clean, installed, pack.Write());
    }

    private static IReadOnlyList<SwShPlacementZone> ReadZones(byte[] data, int bodyLength)
    {
        var zones = SwShPlacementZoneArchive.Parse(data).Zones;
        if (zones.Count != ZoneCount)
            throw new InvalidDataException("Unexpected Wild Area zone count.");
        if (data.Length > bodyLength && !PokemonFollowers.SwShFollowerPlacement.HasFollowerTail(data))
        {
            // A rewritten row can leave older tables unused. The last table must
            // still be referenced and its declared object size must reach the end.
            var last = zones.SelectMany(z => z.RawObjects).SelectMany(o => o.Fields)
                .Select(f => f.TableOffset).DefaultIfEmpty().Max();
            if (last < bodyLength)
                throw new InvalidDataException("Unreferenced Wild Area placement data.");
            var vtable = checked(last - Read(data, last));
            var length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(checked(vtable + 2)));
            if (length != data.Length - last)
                throw new InvalidDataException("Invalid appended Wild Area placement table.");
        }
        return zones;
    }

    // Include conditional actors even if they are hidden on the current save.
    private static void CheckSpace(IReadOnlyList<SwShPlacementZone> zones, Gate[] gates)
    {
        foreach (var npc in zones.SelectMany(z => z.RawObjects).Where(o => o.ObjectType.StartsWith("NPC", StringComparison.Ordinal)))
        foreach (var gate in gates)
        {
            var dx = npc.Transform.X - gate.Position.X;
            var dz = npc.Transform.Z - gate.Position.Z;
            if (npc.ObjectHash == gate.Hash || dx * dx + dz * dz < Clearance * Clearance)
                throw new WeathermanLocationOccupiedException();
        }
    }

    private static byte[] Add(byte[] original, byte[] off, Gate[] gates)
    {
        var size = gates.Sum(g => g.Size);
        var output = new byte[off.Length + size];
        off.AsSpan(0, Insert).CopyTo(output);
        off.AsSpan(Insert).CopyTo(output.AsSpan(Insert + size));
        Put(output, 204, Read(original, 204) - size);
        Put(output, 216, Read(original, 216) - size);
        for (var at = ZoneEntries; at < Insert; at += 4)
            Put(output, at, Read(original, at) + size);

        // Use the original Camping King interaction template for both gates.
        // All pre-existing actors and other zone vectors stay in their original blocks.
        var donor = Target(original, Target(original, Target(original, Motostoke.Entry) + NpcField) + 4);
        var start = Insert;
        foreach (var gate in gates)
        {
            var zone = Target(original, gate.Entry);
            var npcs = Target(original, zone + NpcField);
            var length = 4 * (gate.Count + 1);
            if (!off.AsSpan(zone, ZoneSize).SequenceEqual(original.AsSpan(zone, ZoneSize))
                || !off.AsSpan(npcs, length).SequenceEqual(original.AsSpan(npcs, length)))
                throw new InvalidDataException("Unexpected Wild Area gate layout.");
            var vector = start + ZoneSize;
            var actor = vector + length + 4;
            Put(output, gate.Entry, start - gate.Entry);
            Put(output, start, start - (zone - Read(off, zone) + size));
            for (var field = 4; field < ZoneSize; field += 4)
            {
                var pointer = field == NpcField ? vector : Target(off, zone + field) + size;
                Put(output, start + field, pointer - start - field);
            }
            Put(output, vector, gate.Count + 1);
            for (var field = 4; field < length; field += 4)
                Put(output, vector + field, Target(off, npcs + field) + size - vector - field);
            Put(output, vector + length, actor - (vector + length));

            original.AsSpan(donor, ActorSize).CopyTo(output.AsSpan(actor));
            foreach (var field in new[] { 0, 56, 88, 96, 144, 156, 168 })
                Put(output, actor + field, actor - donor + Read(original, donor + field) - size);
            BinaryPrimitives.WriteUInt64LittleEndian(output.AsSpan(actor + 120), 0xCC2FDFB1297BC7ECUL);
            BinaryPrimitives.WriteUInt64LittleEndian(output.AsSpan(actor + 200), gate.Hash);
            BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(actor + 172), gate.Position.X);
            BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(actor + 176), gate.Position.Y);
            BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(actor + 180), gate.Position.Z);
            BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(actor + 184), gate.Position.RotationY);
            start += gate.Size;
        }
        var zones = ReadZones(output, original.Length + size);
        foreach (var gate in gates)
            if (!zones[gate.Zone].RawObjects.Any(item => item.ObjectType == "NPCType2" && item.ObjectIndex == gate.Count
                && item.ObjectHash == gate.Hash && item.Transform == gate.Position))
                throw new InvalidDataException("The Weatherman actor did not round trip.");
        return output;
    }
}

internal sealed class WeathermanLocationOccupiedException : IOException;
