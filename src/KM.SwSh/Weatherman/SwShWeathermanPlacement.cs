// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Formats.SwSh;

namespace KM.SwSh.Weatherman;

internal static class SwShWeathermanPlacement
{
    internal const string Path = "romfs/bin/archive/field/resident/placement.gfpak";
    private const string Area = "a_wr0101.bin";
    private const int Insert = 352; // Immediately after the 19 zone pointers.
    private const int ZoneSize = 116;
    private const int ActorSize = 224;
    private const int NpcField = 68;
    private const int Clearance = 200;

    private sealed record Gate(int Zone, int Count, string Name, SwShPlacementTransform Position)
    {
        public int Entry => 276 + 4 * Zone;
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

    internal static WeatherChange ReadChange(WeatherFile file, string? requested, out string location)
    {
        var baseline = SwShGfPackFile.Parse(file.Vanilla);
        var original = baseline.GetFileByName(Area);
        if (Convert.ToHexString(SHA256.HashData(original)) != "D1927D86DD60732690016259651C4BEE861521CA419F7D4B87CEA8B9BB35788F")
            throw new InvalidDataException("Unsupported Wild Area placement layout.");
        var pack = SwShGfPackFile.Parse(file.Source);
        var current = pack.GetFileByName(Area);
        var size = current.Length - original.Length;
        location = size == 0 ? "off" : size == Motostoke.Size ? "motostoke"
            : size == Hammerlocke.Size ? "hammerlocke" : size == Motostoke.Size + Hammerlocke.Size ? "both"
            : throw new InvalidDataException("Incompatible Wild Area placement size.");

        // Strip only our inserted blocks. Verify the reconstructed installation
        // byte for byte, including every pointer that crosses the insertion.
        var off = current;
        var clean = file.Source;
        if (size != 0)
        {
            off = [.. current.AsSpan(0, Insert), .. current.AsSpan(Insert + size)];
            foreach (var at in new[] { 204, 216 }.Concat(Enumerable.Range(0, 19).Select(i => 276 + 4 * i)))
                Put(off, at, Read(original, at));
            if (!current.AsSpan().SequenceEqual(Add(original, off, Gates(location))))
                throw new InvalidDataException("The Weatherman placement has been edited.");

            // Remove archive padding only when this was the sole edit.
            baseline.SetFileByName(Area, current);
            if (off.AsSpan().SequenceEqual(original) && file.Source.AsSpan().SequenceEqual(baseline.Write()))
                clean = file.Vanilla;
            else
            {
                pack.SetFileByName(Area, off);
                clean = pack.Write();
            }
        }
        if (requested is null or "off")
            return new(file, clean, size == 0 ? null : file.Source);

        var gates = Gates(requested);
        CheckSpace(off, gates);
        if (location == requested) return new(file, clean, file.Source);
        var target = SwShGfPackFile.Parse(clean);
        target.SetFileByName(Area, Add(original, off, gates));
        return new(file, clean, size == 0 ? null : file.Source, target.Write());
    }

    // Include conditional actors even if they are hidden on the current save.
    private static void CheckSpace(byte[] off, Gate[] gates)
    {
        var zones = SwShPlacementZoneArchive.Parse(off).Zones;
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
        foreach (var at in new[] { 204, 216 })
        {
            if (Read(off, at) != Read(original, at)) throw new InvalidDataException("Wild Area references changed.");
            Put(output, at, Read(off, at) - size);
        }
        for (var at = 276; at < Insert; at += 4)
        {
            if (Read(off, at) != Read(original, at)) throw new InvalidDataException("Wild Area zone references changed.");
            Put(output, at, Read(off, at) + size);
        }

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
        var zones = SwShPlacementZoneArchive.Parse(output).Zones;
        foreach (var gate in gates)
            if (!zones[gate.Zone].RawObjects.Any(item => item.ObjectType == "NPCType2" && item.ObjectIndex == gate.Count
                && item.ObjectHash == gate.Hash && item.Transform == gate.Position))
                throw new InvalidDataException("The Weatherman actor did not round trip.");
        return output;
    }
}

internal sealed class WeathermanLocationOccupiedException : IOException;
