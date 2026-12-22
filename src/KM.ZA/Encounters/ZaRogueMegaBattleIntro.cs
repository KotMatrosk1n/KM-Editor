// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Editing;
using KM.Core.Projects;
using KM.ZA.Workflows;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace KM.ZA.Encounters;

internal sealed record ZaRogueMegaBattleIntro(ZaWorkflowFile Source, byte[]? Output, bool Restore)
{
    public const string VirtualPath = "ik_demo/ee/ee309_3/ee309_3.trtml";

    private const string OriginalHash = "2C6EBDA2E3647AEAFEC8899773E5E8AEDED3DD306D0C349EDA6F8B209E5A88CF";
    private const string ExpandedHash = "D611AB3FB61917848E7300069DFA862988CBB05A3F4421EB230AA337FF2D1846";

    // Only btl_chapter9_02 and btl_chapter9_06 use this three-opponent intro.
    // The first slot determines the size condition for the entire formation.
    public static ZaRogueMegaBattleIntro? Prepare(
        ZaWorkflowFileSource fileSource,
        OpenedProject project,
        EditSession session,
        ZaEncountersWorkflow current,
        ZaEncountersWorkflow effective,
        ZaOutputMode outputMode)
    {
        var trios = current.Tables.Where(table => UsesIntro(table.RawSpawnerId)).ToArray();
        if (!session.PendingEdits.Any(edit =>
                (ZaEncountersWorkflowService.TryParsePokemonDataRecordId(edit.RecordId, out var index)
                    && trios.Any(table => table.Slots.Any(slot => slot.PokemonDataSourceIndex == index)))
                || (ZaEncountersWorkflowService.TryParseSlotRecordId(edit.RecordId, out var tableId, out _)
                    && trios.Any(table => table.TableId == tableId))))
        {
            return null;
        }

        var restore = !effective.Tables.Any(HasReplacementLead);
        if (restore && !trios.Any(HasReplacementLead))
        {
            return null;
        }

        var source = fileSource.Read(project, VirtualPath);
        var hash = ComputeHash(source.Bytes);
        // The latest loose override may belong to a different output mode. Check
        // the actual destination as well before deciding to skip or replace it.
        var target = ZaWorkflowFileSource.ResolveOutputPath(project.Paths, VirtualPath, outputMode);
        var targetHash = File.Exists(target) ? HashTarget(target) : null;
        if (restore)
        {
            // Restore only our exact output, and only after both teams are back to stock leads.
            if (targetHash != ExpandedHash || hash is not (ExpandedHash or OriginalHash))
            {
                return null;
            }

            var original = fileSource.ReadBase(project, VirtualPath);
            return ComputeHash(original.Bytes) == OriginalHash ? new(source, original.Bytes, true) : null;
        }

        if (hash is not (OriginalHash or ExpandedHash)
            || targetHash is not (null or OriginalHash or ExpandedHash))
        {
            throw new InvalidDataException(
                $"The Rogue Mega battle intro {VirtualPath} has an unknown layout or custom edits. "
                + "KM Editor cannot safely add positions for smaller leads. The existing file was left intact.");
        }

        var output = hash == OriginalHash
            ? ExpandSizeConditions(source.Bytes)
            : targetHash == ExpandedHash ? null : source.Bytes;
        return new(source, output, false);
    }

    private static string ComputeHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string HashTarget(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static bool UsesIntro(string? spawnerId) =>
        spawnerId is "id_chapter9_01" or "id_chapter9_05";

    private static bool HasReplacementLead(ZaEncounterTableRecord table) =>
        UsesIntro(table.RawSpawnerId)
        && table.Slots.Any(slot => slot.Slot == 0
            && (slot.Form != 1 || slot.SpeciesId != (table.RawSpawnerId == "id_chapter9_01" ? 115 : 376)));

    // This layout is specific to OriginalHash. The original L and LL tracks are
    // untouched. Share the L events for ATK1, ATK2 and camera with M and S leads.
    private static byte[] ExpandSizeConditions(byte[] source)
    {
        const int vector = 0x78;
        const int trackCount = 16;
        const int extraTracks = 6;
        const int headerSize = 72;
        const int originalEnd = vector + sizeof(int) * (1 + trackCount);
        const int added = extraTracks * (sizeof(int) + headerSize);
        var output = new byte[source.Length + added];
        source.AsSpan(0, originalEnd).CopyTo(output);
        source.AsSpan(originalEnd).CopyTo(output.AsSpan(originalEnd + added));

        int Read(int offset) => BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(offset));
        int Target(int offset) => offset + Read(offset);
        void Write(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(offset), value);
        void PointTo(int offset, int target) => Write(offset, target - offset);
        void Share(int offset, int field) => PointTo(offset, Target(field) + added);
        void ShareVTable(int offset, int table) => Write(offset, offset - (table - Read(table) + added));

        Write(vector, trackCount + extraTracks);
        var entry = vector + sizeof(int);
        var header = originalEnd + extraTracks * sizeof(int);
        for (var index = 0; index < trackCount; index++)
        {
            var track = Target(vector + (index + 1) * sizeof(int));
            PointTo(entry, track + added);
            entry += sizeof(int);
            if (index is not (3 or 4 or 9))
            {
                continue;
            }

            var conditions = Target(track + 12);
            var size = Target(conditions + 4);
            foreach (var category in "MS")
            {
                PointTo(entry, header);
                entry += sizeof(int);
                ShareVTable(header, track);
                Share(header + 4, track + 4);
                Share(header + 8, track + 8);
                PointTo(header + 12, header + 20);
                Write(header + 16, Read(track + 16));

                // Replace just the size condition, preserving all other predicates.
                var count = Read(conditions);
                Write(header + 20, count);
                PointTo(header + 24, header + 44);
                for (var j = 1; j < count; j++)
                {
                    Share(header + 24 + j * sizeof(int), conditions + 4 + j * sizeof(int));
                }

                ShareVTable(header + 44, size);
                Share(header + 48, size + 4);
                PointTo(header + 52, header + 56);
                Write(header + 56, 8);
                "AtkSize"u8.CopyTo(output.AsSpan(header + 60));
                output[header + 67] = (byte)category;
                header += headerSize;
            }
        }

        if (ComputeHash(output) != ExpandedHash)
        {
            throw new InvalidDataException("The generated Rogue Mega battle intro failed verification.");
        }

        return output;
    }
}
