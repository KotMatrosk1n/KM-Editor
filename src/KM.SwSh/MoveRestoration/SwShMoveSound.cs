// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using KM.Formats.Audio;
using KM.Formats.SwSh;
using KM.SwSh.Restoration;

namespace KM.SwSh.MoveRestoration;

// Read only the move bank and the extents of the requested effects. Streamed
// media is often prefetched in DIDX, so that prefix alone is not a full sound.
internal sealed class SwShMoveSound
{
    private sealed record Extent(string File, long Offset, int Size, long Length, DateTime Stamp);
    private readonly Dictionary<uint, Extent> streams = [];
    private readonly Dictionary<uint, byte[]> embedded;
    private readonly Dictionary<(byte, uint), byte[]> objects;
    private readonly SoundBankDocument layout;
    private readonly byte[] header;

    public SwShMoveSound(string root, SwShRestorationDonor donor, byte[] template)
    {
        layout = new SoundBankDocument(template);
        if (layout.Version != 128 || U32(template, 4) != 32 || U32(template, 12) != Hash("ew001"))
            throw new InvalidDataException("Unexpected Sword and Shield move bank layout.");
        header = template[..40];
        var pla = donor == SwShRestorationDonor.LegendsArceus;
        var folder = pla ? Path.Combine(root, "bin/sound/NX64/wwise/bank") : FindMoveBankDirectory(root);
        var path = Path.Combine(folder, "PM_SKILLS.bnk");
        using var file = File.OpenRead(path);
        if (file.Length is < 40 or > 64 * 1024 * 1024)
            throw new InvalidDataException("Invalid donor move bank size.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var bank = new SoundBankDocument(bytes);
        if (bank.Version != (pla ? 135 : donor == SwShRestorationDonor.LegendsZA ? 145 : 140))
            throw new InvalidDataException($"Unsupported {donor} move bank version {bank.Version}.");
        embedded = bank.Media.ToDictionary(m => m.Id, m => m.Bytes);
        objects = bank.Objects.ToDictionary(o => (o.Type, o.Id), o => o.Payload);
        string[] packages = pla ? ["Default.pck"] : donor == SwShRestorationDonor.LegendsZA
            ? ["Stream.pck", "Stream_dlc.pck"] : ["Stream.pck", "SDC0.pck", "SDC2.pck"];
        foreach (var name in packages)
        {
            var package = Path.Combine(folder, name);
            if (File.Exists(package)) Index(package);
        }
    }

    private static string FindMoveBankDirectory(string root)
    {
        var audioRoot = Path.Combine(root, "audio", "wwise", "bin");
        var directories = Directory.EnumerateDirectories(audioRoot).Take(33).ToArray();
        if (directories.Length > 32) throw new InvalidDataException("Donor audio directory count exceeds its budget.");
        var matches = directories.Prepend(audioRoot)
            .Where(directory => File.Exists(Path.Combine(directory, "PM_SKILLS.bnk"))).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Donor move bank is missing or ambiguous.");
        return matches[0];
    }

    private void Index(string path)
    {
        using var file = File.OpenRead(path);
        var prefix = new byte[28];
        file.ReadExactly(prefix);
        var size = U32(prefix, 4);
        if (!prefix.AsSpan(0, 4).SequenceEqual("AKPK"u8) || size is < 24 or > 32 * 1024 * 1024 ||
            size + 8 > file.Length || U32(prefix, 8) != 1)
            throw new InvalidDataException("Invalid Wwise package header.");
        var pos = checked((int)(U32(prefix, 12) + U32(prefix, 16)));
        var table = new byte[size - 20];
        file.ReadExactly(table);
        var count = U32(table, pos);
        if (count > 500000 || pos + 4L + count * 20L > table.Length)
            throw new InvalidDataException("Invalid Wwise media table.");
        var stamp = File.GetLastWriteTimeUtc(path);
        for (var i = 0; i < count; i++)
        {
            var p = pos + 4 + i * 20;
            var offset = checked((long)U32(table, p + 4) * U32(table, p + 12));
            var length = checked((int)U32(table, p + 8));
            if (U32(table, p + 16) != 0) continue;
            if (offset > file.Length - length)
                throw new InvalidDataException("Wwise media extends outside its package.");
            streams[U32(table, p)] = new(path, offset, length, file.Length, stamp);
        }
    }

    private byte[] Clip(byte[] sound)
    {
        var id = U32(sound, 5);
        byte[] clip;
        if (sound[4] == 0 && embedded.TryGetValue(id, out var bytes))
            clip = bytes;
        else if (sound[4] is 1 or 2 && streams.TryGetValue(id, out var extent) && extent.Size is > 0 and <= 16777216)
        {
            using var file = File.OpenRead(extent.File);
            if (file.Length != extent.Length || File.GetLastWriteTimeUtc(extent.File) != extent.Stamp)
                throw new InvalidDataException("The move sound package changed during preparation.");
            file.Position = extent.Offset;
            clip = new byte[extent.Size];
            file.ReadExactly(clip);
        }
        else throw new InvalidDataException($"Missing donor move sound media {id}.");
        if (clip.Length < 44 || !clip.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            U32(clip, 4) != clip.Length - 8 || !clip.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8) ||
            (U32(sound, 0), BinaryPrimitives.ReadUInt16LittleEndian(clip.AsSpan(20))) is not
                ((0x20001, 0x8311) or (0x40001, 0xffff)))
            throw new InvalidDataException($"Unsupported source media for move sound {id}.");
        // Sword and Shield play Vorbis directly. Newer games also use
        // PTADPCM, which loads into a v128 bank but plays silently. Preserve
        // the donor's sample rate, channel layout and samples as embedded PCM.
        if (U32(sound, 0) == 0x20001)
        {
            var decoded = PtAdpcmDecoder.Decode(clip);
            return SoundBankDocument.EncodePcm16(decoded.Samples, decoded.Channels, decoded.SampleRate);
        }
        return clip;
    }

    public byte[] Convert(int id, IEnumerable<SwShMoveTimeline.Cue> cues)
    {
        var name = $"ew{id:D3}";
        var bankId = Hash(name);
        var result = new List<SoundBankObject>();
        var media = new List<SoundBankMedia>();
        long mediaSize = 0;
        var nativeSound = layout.Objects.First(o => o.Type == 2).Payload;
        var nativeAction = layout.Objects.First(o => o.Type == 3).Payload;
        var mixer = layout.Objects.Single(o => o.Type == 7 && o.Id == U32(nativeSound, 21));
        if (nativeSound.Length != 40 || nativeAction.Length != 14 || mixer.Payload.Length != 43 ||
            U32(mixer.Payload, 31) != 2)
            throw new InvalidDataException("Unsupported native move sound structure.");
        var mixerId = Hash(name + "_kme_mixer");
        var mixerData = new List<byte>(mixer.Payload[..31]);
        var children = new Dictionary<uint, uint>();
        var identities = new HashSet<uint> { mixerId };
        foreach (var cue in cues.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var eventId = Hash(cue);
            var evt = Get(4, eventId);
            if (evt.Length < 5 || evt.Length != 1 + 4 * evt[0] || evt[0] > 32)
                throw new InvalidDataException($"Unsupported donor sound event {cue}.");
            var eventData = new byte[evt.Length];
            eventData[0] = evt[0];
            for (int i = 0; i < evt[0]; i++)
            {
                var action = Get(3, U32(evt, 1 + i * 4));
                var sourceId = ResolveSound(U32(action, 2));
                if (action[1] != 4)
                    throw new InvalidDataException($"Unsupported donor sound action {cue}.");
                if (!children.TryGetValue(sourceId, out var child))
                {
                    var source = Get(2, sourceId);
                    var clip = Clip(source);
                    mediaSize += clip.Length;
                    if (mediaSize > 64 * 1024 * 1024)
                        throw new InvalidDataException($"Move {id} exceeds the sound bank size limit.");
                    var key = $"{name}_kme_{sourceId}";
                    child = Hash(key + "_sound");
                    var mediaId = Hash(key + "_media") & 0x3fffffff;
                    var data = nativeSound.ToArray();
                    Put(data, 0, U32(source, 0) == 0x20001 ? 0x10001u : 0x40001u);
                    Put(data, 5, mediaId);
                    Put(data, 9, (uint)clip.Length);
                    Put(data, 21, mixerId);
                    result.Add(new(2, child, data));
                    children.Add(sourceId, child);
                    media.Add(new(mediaId, clip));
                }
                var target = nativeAction.ToArray();
                Put(target, 2, child);
                Put(target, 10, bankId);
                var actionId = Hash($"{name}_kme_action_{eventId}_{i}");
                result.Add(new(3, actionId, target));
                Put(eventData, 1 + i * 4, actionId);
            }
            result.Add(new(4, eventId, eventData));
        }
        if (children.Count == 0 || result.Any(o => !identities.Add(o.Id)))
            throw new InvalidDataException($"Invalid converted move bank for {id}.");
        mixerData.AddRange(BitConverter.GetBytes(children.Count));
        foreach (var child in children.Values) mixerData.AddRange(BitConverter.GetBytes(child));
        result.Add(new(7, mixerId, mixerData.ToArray()));
        // Preserve the native bus and parent routing without retaining a single
        // sound, event or media ID from the layout bank.
        foreach (var obj in layout.Objects.Where(o => o.Type is 7 or 14 && o.Id != mixer.Id))
        {
            var payload = obj.Payload.ToArray();
            if (obj.Id == U32(mixer.Payload, 7))
            {
                if (U32(payload, payload.Length - 4) != mixer.Id)
                    throw new InvalidDataException("Unexpected mixer hierarchy.");
                Put(payload, payload.Length - 4, mixerId);
            }
            result.Add(obj with { Payload = payload });
        }
        return Write(bankId, result, media);

        // Z-A uses a pair of Wwise switches for the same skill. Sword and
        // Shield has neither switch group. Follow each declared default.
        uint ResolveSound(uint key)
        {
            for (var depth = 0; depth < 2 && objects.TryGetValue((6, key), out var node); depth++)
            {
                // Three children, three single-child assignments and three
                // 14-byte child settings. Reject unrecognized layouts.
                var list = node.Length - 98;
                if (list is not (46 or 51 or 62) || U32(node, list - 4) != 3 ||
                    U32(node, list + 12) != 3 || U32(node, list - 13) is not (0x67b14b52 or 0x16113fce))
                    throw new InvalidDataException($"Unsupported switch for move {id} sound {key}.");
                var selected = U32(node, list - 9);
                uint? child = null;
                for (var pos = list + 16; pos < list + 52; pos += 12)
                {
                    if (U32(node, pos + 4) != 1)
                        throw new InvalidDataException($"Invalid switch assignment for move {id}.");
                    if (U32(node, pos) == selected)
                        child = U32(node, pos + 8);
                }
                if (child is null || !Enumerable.Range(0, 3).Any(i => U32(node, list + i * 4) == child))
                    throw new InvalidDataException($"Missing sound switch default for move {id}.");
                key = child.Value;
            }
            return key;
        }

        byte[] Get(byte type, uint key) => objects.GetValueOrDefault((type, key))
            ?? throw new InvalidDataException($"Missing sound object {type}/{key} for move {id}.");
    }

    private byte[] Write(uint id, List<SoundBankObject> records, List<SoundBankMedia> media)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        var start = header.ToArray();
        Put(start, 12, id);
        writer.Write(start);
        writer.Write("DIDX"u8);
        writer.Write(12 * media.Count);
        using var data = new MemoryStream();
        foreach (var clip in media)
        {
            while ((56L + 12L * media.Count + data.Position) % 16 != 0)
                data.WriteByte(0);
            writer.Write(clip.Id);
            writer.Write((int)data.Position);
            writer.Write(clip.Bytes.Length);
            data.Write(clip.Bytes);
        }
        writer.Write("DATA"u8);
        writer.Write((int)data.Length);
        data.WriteTo(output);
        writer.Write("HIRC"u8);
        writer.Write(4 + records.Sum(o => o.Payload.Length + 9));
        writer.Write(records.Count);
        foreach (var obj in records)
        {
            writer.Write(obj.Type);
            writer.Write(4 + obj.Payload.Length);
            writer.Write(obj.Id);
            writer.Write(obj.Payload);
        }
        var bytes = output.ToArray();
        var check = new SoundBankDocument(bytes);
        if (check.Version != 128 || check.Objects.Count != records.Count || check.Media.Count != media.Count ||
            media.Any(m => !check.Media.Single(c => c.Id == m.Id).Bytes.AsSpan().SequenceEqual(m.Bytes)))
            throw new InvalidDataException("Converted move bank did not round trip.");
        return bytes;
    }

    internal static void ValidateBank(SoundBankDocument bank)
    {
        if (bank.Version != 128 || bank.Media.Count == 0)
            throw new InvalidDataException("Invalid move bank.");
        var remaining = bank.Media.ToDictionary(clip => clip.Id, clip => clip.Bytes);
        foreach (var obj in bank.Objects.Where(obj => obj.Type == 2))
        {
            var sound = obj.Payload;
            if (sound.Length != 40 || sound[4] != 0 ||
                !remaining.Remove(U32(sound, 5), out var bytes) || bytes.Length != U32(sound, 9) ||
                bytes.Length < 44 || !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
                U32(bytes, 4) != bytes.Length - 8 || !bytes.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8) ||
                (U32(sound, 0), BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20))) is not
                    ((0x10001, 0xfffe) or (0x40001, 0xffff)))
                throw new InvalidDataException("The move sound format is incompatible. Stage the move again from its source game.");
        }
        if (remaining.Count != 0)
            throw new InvalidDataException("Unreferenced move sound media.");
    }

    private static uint Hash(string value) => SwShVoiceWriter.Hash(value);
    private static void Put(byte[] bytes, int pos, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(pos), value);
    private static uint U32(byte[] bytes, int pos) => pos < 0 || pos > bytes.Length - 4
        ? throw new InvalidDataException("Truncated move sound data.")
        : BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos));
}
