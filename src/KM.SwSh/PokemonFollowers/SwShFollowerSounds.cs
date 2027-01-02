// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using KM.Formats.Audio;

namespace KM.SwSh.PokemonFollowers;

internal static class SwShFollowerSounds
{
    private sealed record Cue(string Bank, uint Source, uint Media, int Size, string Digest);
    private static readonly Cue[] Cues =
    [
        new("PL", 525738008, 794413093, 10852, "85FDDBD8CAA4EA1968A4C4BF01482919E216FD8FD63C43A1A9252F361541BD65"),
        new("PL", 807220349, 794413094, 9843, "10703F7C6DBC8259CBA93E7594AB4EEC2BAE1DA66C1B36110E8CE83288BFF02D"),
        new("PL", 854420457, 794413095, 9112, "110E4340CA6AB940BDD41616D5515D13ED4790BC798CE5F5A97408AC96A29F8F"),
        new("Stream", 891192267, 794413096, 4121, "7C71DE88B2B5F9939D78CEA46F9B3C14F80945F47C777A864EE00DB685468A62"),
        new("DIALOG", 426630642, 312063186, 5087, "57AFBE3677A82520CDF3BE506B12981823E9CE4D86DC97C5EA405C26D439F653"),
        new("DIALOG", 189690791, 205003519, 4498, "FC3F8B47A59F790CC0F7F7BA33219C3449054343A8490BB690A5981039F9F2D5"),
        new("BATTLE_SYSTEM", 297928524, 985590043, 21728, "D27002D1779472C27C8754C4582E820B0A698604A6B12E475A562A5ACE40FA2A")
    ];

    internal static string EventName(uint id) => FormattableString.Invariant($"kme_send_{id}");

    // Use the target game's Wwise object layout and audio bus, importing only
    // the selected media from the newer banks and stream package.
    private static List<SoundBankObject> Objects(SoundBankDocument bank)
    {
        if (bank.Version != 128) throw new InvalidDataException("Unsupported sound bank version.");
        byte[] Get(byte type, uint id) => bank.Objects.Single(o => o.Type == type && o.Id == id).Payload;
        var whistle = Get(4, 2587258033);
        var action = Get(3, BinaryPrimitives.ReadUInt32LittleEndian(whistle.AsSpan(1)));
        if (BinaryPrimitives.ReadUInt32LittleEndian(action.AsSpan(2)) != 905793391) throw new InvalidDataException();
        var sound = Get(2, 905793391);
        var objects = new List<SoundBankObject>();
        for (var i = 0; i < Cues.Length; i++)
        {
            var cue = Cues[i];
            var sid = 18101000u + (uint)i;
            var aid = 18101020u + (uint)i;
            var eid = EventName(cue.Source).Aggregate(2166136261u, (h, c) => unchecked(h * 16777619 ^ c));
            var voice = sound.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(voice.AsSpan(5), cue.Media);
            BinaryPrimitives.WriteInt32LittleEndian(voice.AsSpan(9), cue.Size);
            var play = action.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(play.AsSpan(2), sid);
            byte[] post = [1, 0, 0, 0, 0];
            BinaryPrimitives.WriteUInt32LittleEndian(post.AsSpan(1), aid);
            objects.Add(new(2, sid, voice));
            objects.Add(new(3, aid, play));
            objects.Add(new(4, eid, post));
        }
        return objects;
    }

    internal static FollowerChange Inspect(FollowerFile file, bool? requested, FollowerSource source)
    {
        var original = new SoundBankDocument(file.Vanilla);
        var bank = file.Layered ? new SoundBankDocument(file.Source) : original;
        var objects = Objects(original);
        var installed = bank.Media.Any(m => Cues.Any(c => c.Media == m.Id));
        foreach (var obj in objects)
        {
            var matches = bank.Objects.Where(item => item.Id == obj.Id).ToArray();
            if (installed ? matches.Length != 1 || matches[0].Type != obj.Type ||
                !matches[0].Payload.AsSpan().SequenceEqual(obj.Payload) : matches.Length != 0)
                throw new InvalidDataException("Unexpected follower sound object.");
        }
        if (!installed && requested is not true) return new(file, false, file.Source);
        var media = new List<SoundBankMedia>();
        foreach (var group in Cues.GroupBy(c => c.Bank))
        {
            var donor = installed ? bank : group.Key == "Stream" ? null : source.ReadBank(group.Key);
            foreach (var cue in group)
            {
                var bytes = donor is null ? source.ReadStream(cue.Source, cue.Size)
                    : donor.Media.Single(m => m.Id == (installed ? cue.Media : cue.Source)).Bytes;
                if (bytes.Length != cue.Size || SwShFollowerMotion.Digest(bytes) != cue.Digest)
                    throw new InvalidDataException("Unexpected follower sound media.");
                media.Add(new(cue.Media, bytes));
            }
        }
        if (installed && requested is not false) return new(file, true, file.Source);
        if (!installed) return new(file, false, bank.Compose(objects, media));
        return new(file, true, original.Compose(objects, media).AsSpan().SequenceEqual(file.Source)
            ? file.Vanilla : bank.Compose([], [], objects, media));
    }
}
