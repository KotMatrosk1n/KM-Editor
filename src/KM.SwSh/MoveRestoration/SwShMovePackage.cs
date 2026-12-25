// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Formats.Audio;
using KM.Formats.SwSh;
using KM.SwSh.Editing;
using KM.SwSh.Restoration;

namespace KM.SwSh.MoveRestoration;

// Keep only a content digest in the edit session. File paths are derived from
// the validated move number and the asset ordinal, never from the artifact.
internal sealed record SwShMovePackage(byte[][] Assets, IReadOnlyDictionary<string, string> Descriptions,
    byte[]? Record, IReadOnlyDictionary<string, string>? Names)
{
    internal static string PathFor(int id, int index) => index switch
    {
        0 => SwShMoveRestoration.SequencePath(id),
        1 => $"romfs/bin/sound/NX64/wwise/bank/ew{id:D3}.bnk",
        _ => $"romfs/bin/archive/battle/effect/ew{id:D3}_kme_{index - 2:D2}.gfpak"
    };

    internal static string Store(ProjectPaths paths, int id, IReadOnlyDictionary<string, byte[]> files,
        IReadOnlyDictionary<string, string> descriptions, byte[]? record, IReadOnlyDictionary<string, string>? names)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("KMMS2"u8);
        writer.Write(id);
        writer.Write(files.Count);
        for (var index = 0; index < files.Count; index++)
        {
            if (!files.TryGetValue(PathFor(id, index), out var bytes))
                throw new InvalidDataException($"Missing asset {index} for move {id}.");
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
        foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
            writer.Write(descriptions[language]);
        if (id > SwShMoveRestoration.LastOriginalId)
        {
            writer.Write(record!.Length);
            writer.Write(record);
            foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
                writer.Write(names![language]);
        }
        var data = stream.ToArray();
        _ = Parse(id, data);
        using var lease = OutputTransactionCoordinator.ForProject(paths).StorePreservationArtifactAsync(data).GetAwaiter().GetResult();
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    internal static SwShMovePackage Load(ProjectPaths paths, int id, string hash)
    {
        // The apply snapshot contains the reviewed game files. Staged assets
        // belong to the original project and stay leased across snapshot reads.
        var project = SwShChangePlanSourceGuard.OriginalPaths(paths);
        var data = SwShRestorationReadScope.Find(project)?.ReadBytes(hash)
            ?? OutputTransactionCoordinator.ForProject(project).ReadPreservationArtifactAsync(hash).GetAwaiter().GetResult();
        if (Convert.ToHexStringLower(SHA256.HashData(data)) != hash)
            throw new InvalidDataException($"The staged assets for move {id} changed.");
        return Parse(id, data);
    }

    private static SwShMovePackage Parse(int id, byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        using var reader = new BinaryReader(stream);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("KMMS2"u8) || reader.ReadInt32() != id)
            throw new InvalidDataException("Staged move identity mismatch.");
        var count = reader.ReadInt32();
        if (count is < 3 or > 514) throw new InvalidDataException("Invalid move asset count.");
        var assets = new byte[count][];
        for (var i = 0; i < count; i++)
        {
            var length = reader.ReadInt32();
            if (length <= 0 || length > stream.Length - stream.Position)
                throw new InvalidDataException("Truncated move asset.");
            var bytes = assets[i] = reader.ReadBytes(length);
            if (i == 0)
            {
                var sequence = SwShBseqFile.Parse(bytes);
                if (sequence.FrameCount == 0 || sequence.Commands.Count == 0)
                    throw new InvalidDataException("Empty move animation.");
            }
            else if (i == 1)
            {
                SwShMoveSound.ValidateBank(new SoundBankDocument(bytes));
            }
            else
            {
                var name = $"ew{id:D3}_kme_{i - 2:D2}";
                var particle = SwShGfPackFile.Parse(bytes).GetFileByName(name + ".ptcl");
                SwShMovePresentation.ProcessParticle(particle, name, convert: false);
            }
        }
        var descriptions = SwShGameTextLanguage.SupportedMessageLanguages.ToDictionary(key => key, _ => reader.ReadString());
        byte[]? record = null;
        Dictionary<string, string>? names = null;
        if (id > SwShMoveRestoration.LastOriginalId)
        {
            var length = reader.ReadInt32();
            if (length is <= 0 or > 4096) throw new InvalidDataException("Invalid staged move size.");
            record = reader.ReadBytes(length);
            var move = SwShMoveRestoration.ParseMove(id, record).Record;
            if (!move.CanUseMove || move.Secondary.EffectSequence > 441 || move.Secondary.Inflict is 46 or 47 or 48)
                throw new InvalidDataException("Invalid staged move record.");
            names = SwShGameTextLanguage.SupportedMessageLanguages.ToDictionary(key => key, _ => reader.ReadString());
            if (names.Values.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 100 || value.Contains('[')))
                throw new InvalidDataException($"Invalid staged move name for move {id}.");
        }
        if (descriptions.Values.Any(text => string.IsNullOrWhiteSpace(text) || text.Length > 1024) || stream.Position != stream.Length)
            throw new InvalidDataException("Invalid staged move text.");
        return new(assets, descriptions, record, names);
    }
}
