// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Text;
using KM.Formats.SwSh;
using KM.Formats.Audio;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMovePresentation
{
    // Shared binary version, endianness, alignment and section layout
    // of the VFXB resources supported by the Sword and Shield runtime.
    private static ReadOnlySpan<byte> ParticleHeader =>
        [0, 4, 0x16, 0, 0xff, 0xfe, 0x0c, 0x40, 0x20, 0, 0, 0, 0, 0, 0x40, 0, 0, 0, 0, 0];

    private sealed record Command(int Start, int End, int Group, ulong Hash, byte[] Data);

    // These moves retain their own effects and events. Their original
    // sequencing is missing, so supply explicit timing for each move.
    internal static byte[] Native(int id, byte category, Func<string, byte[]> read)
    {
        var timeline = id switch
        {
            2 => new SwShMoveTimeline(52, 2, 20,
                [new("ew002_tail", 9, 23, false), new("ew002_hit", 20, 42, true)],
                [new("Play_ew002_01", 9, false), new("Play_ew002_02", 20, true)]),
            3 => new SwShMoveTimeline(32, 1, 12,
                [new("ew003_tail", 4, 19, false), new("ew003_hit", 12, 30, true)],
                [new("Play_ew003_01", 4, false), new("Play_ew003_02", 12, true)]),
            49 => new SwShMoveTimeline(52, 2, 22,
                [new("ew049_sonic", 6, 24, false) { Transforms = [new(6, 22, new(0, 0, 0), false, 1, 5)] },
                    new("ew049_df_hit", 22, 45, true)],
                [new("Play_ew049", 6, false)]),
            82 => new SwShMoveTimeline(68, 2, 30,
                [new("ew082_muzzle", 6, 25, false),
                    new("ew082_bullet", 11, 31, false) { Transforms = [new(11, 30, new(0, 0, 0), false, 1, 5)] },
                    new("ew082_hit", 30, 60, true)],
                [new("Play_ew082", 6, false)]),
            96 => new SwShMoveTimeline(80, 0, null,
                [new("ew096_at_ring", 3, 68, false), new("ew096_fill", 14, 64, false)],
                [new("Play_ew096", 3, false)]),
            125 => new SwShMoveTimeline(54, 1, 20,
                [new("ew125_at_fol01", 6, 28, false), new("ew125_df_hit", 20, 50, true)],
                [new("Play_ew125", 6, false)]),
            148 => new SwShMoveTimeline(64, 1, null,
                [new("ew148_at_start", 4, 45, false), new("ew148_cam_flash01", 20, 60, false)],
                [new("Play_ew148", 4, false)]),
            158 => new SwShMoveTimeline(60, 2, 24,
                [new("ew158_line", 7, 27, false), new("ew158_df_hit01_tooth", 12, 43, true),
                    new("ew158_df_clap_hit", 24, 54, true)],
                [new("Play_ew158", 7, true)]),
            159 => new SwShMoveTimeline(72, 1, null,
                [new("ew159_at_start", 4, 66, false)],
                [new("Play_ew159", 4, false)]),
            171 => new SwShMoveTimeline(90, 1, null,
                [new("ew171_df_root", 8, 78, true), new("ew171_df_maru_aura", 12, 74, true),
                    new("ew171_df_hit01", 36, 66, true)],
                [new("Play_ew171", 8, true)]),
            228 => new SwShMoveTimeline(52, 1, 21,
                [new("ew228_df_sweat01", 4, 25, true), new("ew228_df_hit", 21, 48, true)],
                [new("Play_ew228", 4, true)]),
            671 => new SwShMoveTimeline(90, 1, null,
                [new("ew671_tail", 4, 24, false), new("ew671_bg_light", 20, 79, true),
                    new("ew671_flashA", 27, 49, true), new("ew671_body_kira", 30, 85, true)],
                [new("Play_ew671_01", 4, false), new("Play_ew671_02", 20, true),
                    new("Play_ew671_03", 27, true), new("Play_ew671_04", 36, true)]),
            _ => throw new InvalidDataException("Missing native move timing.")
        };
        var bank = read(SwShMovePackage.PathFor(id, 1));
        var audio = new SoundBankDocument(bank);
        if (audio.Version != 128 || audio.Media.Count == 0 || timeline.Audio.Any(cue =>
                !audio.Objects.Any(obj => obj.Type == 4 && obj.Id == SwShVoiceWriter.Hash(cue.Name))))
            throw new InvalidDataException($"Missing sound events for move {id}.");
        var layout = SwShBseqFile.Parse(read(SwShMoveRestoration.SequencePath(1)));
        return Convert(id, category, [timeline], read, layout, bank, native: true)[SwShMoveRestoration.SequencePath(id)];
    }

    internal static Dictionary<string, byte[]> Convert(int id, byte category, SwShMoveTimeline[] hits, Func<string, byte[]> read,
        SwShBseqFile layout, byte[] bank, bool native = false)
    {
        if (hits.Length is 0 or > 5 || hits.Any(hit => hit.Frames <= 0 ||
                hit.Particles.Length is 0 or > 512 || hit.Audio.Length is 0 or > 512))
            throw new InvalidDataException($"Incomplete move {id} timeline.");
        // Razor Wind, Heal Block and Magnet Bomb use short bursts that can
        // disappear between updates. Keep the sequence open through the last burst.
        if (id is 13 or 377 or 443)
            hits = hits.Select(hit =>
            {
                var particles = hit.Particles.Select(p => p with { End = Math.Max(p.End, p.Start + (id == 377 ? 30 : 15)) }).ToArray();
                return hit with { Particles = particles, Frames = Math.Max(hit.Frames, particles.Max(p => p.End)) };
            }).ToArray();
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var packed = new Dictionary<string, string>(StringComparer.Ordinal);
        var commands = new List<Command>();
        var bankName = $"ew{id:D3}";
        files.Add($"romfs/bin/sound/NX64/wwise/bank/{bankName}.bnk", bank);
        var last = hits.Sum(part => part.Frames) + 2 * (hits.Length - 1);
        // These emitters end at the original final frame. Leave a short
        // cleanup window before the camera resets, including at 30 FPS.
        if (id is 13 or 377 or 443 or 617 or 920) last += 8;
        var repeat = id switch { 3 or 4 => 5, 860 => 6, _ => hits.Length };
        if (repeat > 1)
        {
            // SpecialChainAttakDefine is the native spelling. All six pairs
            // can be used. Population Bomb repeats the same section throughout.
            var ranges = new int[12];
            for (var i = 0; i < repeat; i++)
            {
                var begin = i == 0 || hits.Length == 1 ? 0 : ranges[i * 2 - 1] + 2;
                ranges[i * 2] = begin;
                ranges[i * 2 + 1] = begin + hits[hits.Length == 1 ? 0 : i].Frames;
            }
            Add("SpecialChainAttakDefine", 0, 0, 0, ranges.Cast<object>().ToArray());
        }
        Add("DummyLabel", 0, last, 0);
        Add("CameraReset", 0, 0, 0, 0);
        Add("GaugeDispAll", 0, 0, 0, 0);
        Add("OrionSoundLoadBank", 0, 0, 100, Text(bankName, 128));
        var soundGroup = 100;
        var group = 1;
        var offset = 0;
        foreach (var timeline in hits)
        {
            AddHit(timeline);
            offset += timeline.Frames + 2;
        }
        Add("CameraResetFieldAll", last, last, 0, 0);
        files.Add(SwShMoveRestoration.SequencePath(id), Write(layout, last, commands));
        return files;

        void AddHit(SwShMoveTimeline timeline)
        {
            foreach (var cue in timeline.Audio)
            {
                soundGroup++;
                var name = Text(cue.Name, 128);
                At("Orion3DSoundCreate", 0, 0, soundGroup, name);
                At("Orion3DSoundFollowPoke", 0, 0, soundGroup, cue.Defender ? 1 : 0, 0, 0, 0, 0, 0, 1, 0);
                At("Orion3DSoundPostEvent", cue.Start, cue.Start, soundGroup, name);
            }
            At("PokemonAttackMotion", timeline.Motion, timeline.Motion, 0, 0, AttackMotion(id, category));
            if (timeline.Hit is int hit)
            {
                var show = Math.Max(0, hit - 10);
                At("GaugeDisp", show, show, 0, 1, 1, 0);
                At("PokemonMotion", hit, hit, 1, 1, 16);
                At("HitBack", hit, hit, 1, 1, 1);
                At("GaugeDamage", hit, hit, 0, 1, 0);
            }
            foreach (var particle in timeline.Particles)
            {
                if (!packed.TryGetValue(particle.Source, out var path))
                {
                    var vfx = native
                        ? SwShGfPackFile.Parse(read($"romfs/bin/archive/battle/effect/{particle.Source}.gfpak"))
                            .GetFileByName(particle.Source + ".ptcl")
                        : read(particle.Source);
                    if (vfx.Length < 32 || !vfx.AsSpan(0, 8).SequenceEqual("VFXB    "u8) ||
                        !vfx.AsSpan(8, 20).SequenceEqual(ParticleHeader) ||
                        BinaryPrimitives.ReadUInt32LittleEndian(vfx.AsSpan(28)) != vfx.Length)
                        throw new InvalidDataException($"Invalid particle resource for move {id} at {particle.Source}.");
                    var name = native ? particle.Source : $"{bankName}_kme_{packed.Count:D2}";
                    path = $"bin/battle/waza/particle/{bankName}/{name}.ptcl";
                    if (!native)
                    {
                        vfx = PrepareParticle(vfx, name);
                        var pack = SwShGfPackFile.CreateSingleFile(new(path, vfx, SwShGfPackCompressionType.Lz4)).Write();
                        if (!SwShGfPackFile.Parse(pack).GetFileByName(name + ".ptcl").AsSpan().SequenceEqual(vfx))
                            throw new InvalidDataException($"Particle resource did not round trip for move {id}.");
                        files.Add($"romfs/bin/archive/battle/effect/{name}.gfpak", pack);
                    }
                    packed.Add(particle.Source, path);
                }
                group++;
                // A one-frame imported burst can miss its stop at 30 FPS,
                // leaving the effect over subsequent turns. Keep the five
                // affected bursts alive across updates before retiming.
                var end = id is 617 or 920 && particle.End == particle.Start + 1
                    ? particle.Start + 3
                    : particle.End;
                At("ParticleCreate", particle.Start, end, group, Text("data:/" + path, 256), 0, 0, 0, 6, 0, 0);
                // Imported emitter coordinates and sizes are in meters. Sword and Shield
                // use centimeters. Convert every key, including later interpolation targets.
                // Mud Bomb's three incoming projectiles grow to 14 times their
                // initial size. Only scale those down, leaving the splashes intact.
                var unit = id switch
                {
                    13 => 6f,
                    171 => 3f,
                    // The Z-A Heal Block flash covers the field at full conversion scale.
                    377 => 9f,
                    443 => 35f,
                    426 when particle.Transforms.Any(k => k.Scale && k.Value.X >= 14f) => 4f,
                    _ => native ? 1f : 100f
                };
                if ((!native || id == 171) && !particle.Transforms.Any(k => k.Scale && k.Start == particle.Start && k.End == particle.Start))
                    At("ParticleScale", particle.Start, particle.Start, group, unit, unit, unit, 0, 0);
                if (!particle.Transforms.Any(k => !k.Scale && k.Start == particle.Start && k.End == particle.Start))
                    At("ParticleMoveRelativePoke", particle.Start, particle.Start, group,
                        particle.Defender ? 1 : 0, 5, 0, 0x41200000, 0, 100, 0, 0, 1, 1, 0, 0, 1, 1, 1);
                foreach (var key in particle.Transforms)
                {
                    var v = key.Value;
                    if (key.Scale)
                        At("ParticleScale", key.Start, key.End, group, v.X * unit, v.Y * unit, v.Z * unit, 0, 0);
                    else
                        At("ParticleMoveRelativePoke", key.Start, key.End, group, key.Target, key.Node,
                            v.X * 100, v.Y * 100, v.Z * 100, key.Rate, key.Flip ? 1 : 0, key.AdjustSize ? 1 : 0,
                            key.Rotate ? 1 : 0, 1, 0, 0, 1, 1, 1);
                }
            }
            At("PokemonMoveReset", Math.Max(0, timeline.Frames - 10), timeline.Frames, 0, 0, 0);
            void At(string command, int start, int end, int number, params object[] fields)
            {
                if (start < 0 || end > timeline.Frames)
                    throw new InvalidDataException($"Invalid {command} timing for move {id}.");
                Add(command, start + offset, end + offset, number, fields);
            }
        }

        void Add(string command, int frame, int end, int number, params object[] fields)
            => AddCommand(commands, id, last, command, frame, end, number, fields);
    }

    private static void AddCommand(List<Command> commands, int id, int last,
        string command, int frame, int end, int number, params object[] fields)
    {
        if (frame < 0 || end < frame || end > last)
            throw new InvalidDataException($"Move {id} has an invalid {command} frame range {frame} to {end} of {last}.");
        var def = SwShBseqCommandReference.CommandsByName[command];
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var field in fields)
            if (field is byte[] bytes) writer.Write(bytes);
            else if (field is float value) writer.Write(value);
            else writer.Write((int)field);
        if (buffer.Length != def.PayloadLength)
            throw new InvalidDataException($"Unexpected {command} command size {buffer.Length} for {def.PayloadLength}.");
        commands.Add(new(frame, end, number, def.Hash, buffer.ToArray()));
    }

    private static byte[] Text(string value, int length)
    {
        if (value.Length >= length || value.Any(c => c is < ' ' or > '~'))
            throw new InvalidDataException("Invalid Sword and Shield move resource name.");
        var result = new byte[length];
        Encoding.ASCII.GetBytes(value, result);
        return result;
    }

    // The Z-A timeline combines the wind-up and strike. For the turn
    // spent charging use just the first emitter and its sound, without
    // moving the defender or displaying damage before the attack.
    internal static byte[] RazorWindCharge(byte[] attack)
    {
        var layout = SwShBseqFile.Parse(attack);
        var create = SwShBseqCommandReference.CommandsByName["ParticleCreate"].Hash;
        var wind = layout.Commands.Single(c => c.GroupNumber == 2 && c.Hash == create);
        var frames = checked((int)wind.EndFrame + 4);
        var commands = new List<Command>();
        AddCommand(commands, 13, frames, "DummyLabel", 0, frames, 0);
        AddCommand(commands, 13, frames, "CameraReset", 0, 0, 0, 0);
        AddCommand(commands, 13, frames, "GaugeDispAll", 0, 0, 0, 0);
        foreach (var c in layout.Commands.Where(c => c.GroupNumber is 2 or 100 or 101))
        {
            if (c.EndFrame > frames) throw new InvalidDataException("Unexpected Razor Wind charge timing.");
            commands.Add(new((int)c.StartFrame, (int)c.EndFrame, (int)c.GroupNumber, c.Hash,
                attack.AsSpan(c.PayloadOffset, c.PayloadLength).ToArray()));
        }
        AddCommand(commands, 13, frames, "CameraResetFieldAll", frames, frames, 0, 0);
        return Write(layout, frames, commands);
    }

    private static byte[] Write(SwShBseqFile layout, int frames, List<Command> commands)
    {
        if (layout.Commands.Count == 0 || layout.GroupOptionCount != 32 || layout.Commands[0].GroupOptions.Any(o => o.Value != 0))
            throw new InvalidDataException("Unexpected native battle sequence layout.");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("SESD"u8);
        writer.Write(layout.Version);
        writer.Write(0);
        writer.Write(frames);
        writer.Write(layout.GroupOptionCount);
        writer.Write(layout.CommandDefinitions.Count);
        foreach (var definition in layout.CommandDefinitions)
        {
            writer.Write(definition.Hash);
            writer.Write(definition.PayloadLength);
        }
        foreach (var cmd in commands.OrderBy(c => c.Start))
        {
            writer.Write(cmd.Start);
            writer.Write(cmd.End);
            writer.Write(cmd.Group);
            foreach (var option in layout.Commands[0].GroupOptions)
            {
                writer.Write(option.Hash);
                writer.Write(0);
            }
            writer.Write(cmd.Hash);
            writer.Write(cmd.Data);
        }
        writer.Write(uint.MaxValue);
        var bytes = stream.ToArray();
        var parsed = SwShBseqFile.Parse(bytes);
        if (parsed.FrameCount != frames || parsed.Commands.Count != commands.Count)
            throw new InvalidDataException("Converted move timeline did not round trip.");
        return bytes;
    }
}
