// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using KM.Formats.Audio;

namespace KM.Formats.SwSh;

public static partial class SwShVoiceWriter
{
    public static (bool Found, bool NeedsRepair, byte[]? UpdatedBank) BalanceCries(byte[] bank,
        IEnumerable<(int Species, int Form)> identities, bool inspectOnly)
    {
        var layout = SoundBankDocument.ReadLayout(bank);
        var header = layout.Chunks["BKHD"];
        if (header.Count < 4 || BinaryPrimitives.ReadUInt32LittleEndian(header) != 128)
            throw new InvalidDataException("Restored cry volume requires a version 128 sound bank.");

        var nodes = new Dictionary<(byte, uint), SoundBankObject?>();
        foreach (var item in layout.Objects)
            if (!nodes.TryAdd((item.Type, item.Id), item)) nodes[(item.Type, item.Id)] = null;
        SoundBankObject? Find(byte type, uint id) => nodes.GetValueOrDefault((type, id));
        var measurements = new Dictionary<(uint Plugin, ReadOnlyMemory<byte> Media), SwShCryLoudness>();
        var changes = new Dictionary<SoundBankObject, byte[]>();
        var found = false;
        foreach (var (species, form) in identities.Distinct())
        {
            uint Owned(string suffix) => Hash(OwnedName(species, form, suffix));
            foreach (var family in new[] { "", "EV_", "Btl_" })
            {
                var parent = Owned(family + "parent");
                var mixer = Find(7, parent)?.Payload;
                // The writer's neutral mixer has no gain, effects or random properties.
                if (mixer is not { Length: >= 30 } || mixer[12] != 0 || mixer[13] != 0
                    || Read(mixer, 26) * 4L != mixer.Length - 30 || Read(mixer, 26) > States.Count * 2) continue;
                foreach (var state in family.Length == 0 ? States : NativeStates)
                {
                    var evt = Find(4, Hash(EventName(species, form, family, state)))?.Payload;
                    if (evt is not { Length: 5 or 9 } || evt[0] * 4 + 1 != evt.Length) continue;
                    SoundBankObject? Layer(int layer)
                    {
                        var prefix = family + state + LayerSuffix(layer);
                        var actionId = Owned(prefix + "_action");
                        var soundId = Owned(prefix + "_sound");
                        if (Read(evt, 1 + layer * 4) != actionId || !HasChild(mixer, soundId)) return null;
                        var action = Find(3, actionId)?.Payload;
                        if (action is not { Length: 14 } || action[0] != 3 || action[1] != 4
                            || Read(action, 2) != soundId || action[6] != 0 || action[7] != 0 || action[8] != 0) return null;
                        var sound = Find(2, soundId);
                        if (sound?.Payload is not { Length: >= 40 } payload || payload[4] != 0
                            || Read(payload, 5) != MediaId(species, state, form, layer) || Read(payload, 21) != parent
                            || Read(payload, 13) != 0 || Read(payload, 17) != 0 || payload[25] != 0) return null;
                        return sound;
                    }

                    // Do not raise a mix with another audible layer. The current
                    // Z-A secondaries carry an intentional volume of -96.3 dB.
                    if (evt[0] == 2 && !IsMuted(Layer(1)?.Payload)) continue;
                    var sound = Layer(0);
                    if (sound is null) continue;
                    var source = sound.Payload;
                    if (!layout.Media.TryGetValue(Read(source, 5), out var media) || Read(source, 9) != media.Length) continue;
                    // Only add Volume (0) to a stock template or one with donor
                    // MakeupGain (6). An existing volume is always authoritative.
                    var count = source[26];
                    if (source.AsSpan(26, 3) is [1, 0, _] or [2, 6, 0])
                    {
                        found = true;
                        continue;
                    }
                    if (count > 1 || count == 1 && source[27] != 6) continue;
                    var randomAt = 27 + count * 5;
                    var hasPitch = source[randomAt] == 1 && source[randomAt + 1] == 2;
                    if (source[randomAt] != 0 && !hasPitch || source.Length != randomAt + (hasPitch ? 22 : 13)) continue;
                    var makeup = count == 0 ? 0 : BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(28));
                    if (!float.IsFinite(makeup) || makeup is <= -96 or > 24) continue;
                    var plugin = Read(source, 0);
                    if (!measurements.TryGetValue((plugin, media), out var levels))
                        measurements.Add((plugin, media), levels = SwShCryLoudness.Measure(plugin, media.Span));
                    if (levels == default) continue;
                    found = true;
                    var gain = levels.Boost(state, makeup);
                    if (gain <= 0) continue;
                    if (inspectOnly) return (true, true, null);
                    // Wwise stores the property IDs together, followed by their
                    // four-byte values and then any random pitch range.
                    var result = new byte[source.Length + 5];
                    source.AsSpan(0, 27 + count).CopyTo(result);
                    result[26]++;
                    result[27 + count] = 0;
                    source.AsSpan(27 + count, count * 4).CopyTo(result.AsSpan(28 + count));
                    BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(randomAt + 1), gain);
                    source.AsSpan(randomAt).CopyTo(result.AsSpan(randomAt + 5));
                    changes.Add(sound, result);
                }
            }
        }
        return (found, changes.Count > 0, changes.Count == 0 ? null : layout.ReplaceObjects(changes));
    }

    private static bool HasChild(byte[] mixer, uint id)
    {
        for (var offset = 30; offset < mixer.Length; offset += 4)
            if (Read(mixer, offset) == id) return true;
        return false;
    }

    private static bool IsMuted(byte[]? sound) => sound is { Length: >= 50 }
        && sound[26] == 2 && sound[27] == 6 && sound[28] == 0
        && BinaryPrimitives.ReadSingleLittleEndian(sound.AsSpan(33)) <= -96;
}
