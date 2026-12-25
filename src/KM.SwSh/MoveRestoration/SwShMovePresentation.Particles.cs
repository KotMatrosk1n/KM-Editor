// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMovePresentation
{
    // Resolve each stage through its owning shader archive. Arbitrary occurrences
    // of the control signature also occur in the compiled program data.
    private static byte[] PrepareParticle(byte[] source, string name)
    {
        var particle = source.ToArray();
        ProcessParticle(particle, name, convert: true);
        return particle;
    }

    internal static void ProcessParticle(byte[] particle, string name, bool convert)
    {
        if (particle.Length < 0xe8 || !particle.AsSpan(0, 8).SequenceEqual("VFXB    "u8) ||
            !particle.AsSpan(8, 20).SequenceEqual(ParticleHeader) ||
            BinaryPrimitives.ReadInt32LittleEndian(particle.AsSpan(28)) != particle.Length ||
            !particle.AsSpan(0x40, 4).SequenceEqual("ESTA"u8) ||
            BinaryPrimitives.ReadInt32LittleEndian(particle.AsSpan(0x5c)) != 1 ||
            !particle.AsSpan(0x60, 4).SequenceEqual("ESET"u8))
            throw new InvalidDataException($"Unsupported emitter set for {name}.");

        var label = particle.AsSpan(0x90, 64);
        if (convert)
        {
            label.Clear();
            Encoding.ASCII.GetBytes(name, label);
        }
        else if (!label.SequenceEqual(Text(name, 64)))
            throw new InvalidDataException($"Unexpected emitter name for {name}.");

        var count = 0;
        for (var offset = 4096; offset <= particle.Length - 0xc0; offset += 4096)
        {
            var block = particle.AsSpan(offset);
            if (!block[..4].SequenceEqual("BNSH"u8)) continue;
            var size = Int(block, 28);
            if (size < 0xc0 || size > block.Length || Int(block, 8) is not (0x2010b or 0x2010c or 0x20400))
                throw new InvalidDataException($"Unsupported particle shader archive for {name}.");
            block = block[..size];
            var variations = Int(block, 124);
            if (variations is < 1 or > 1024 || variations > (size - 0xc0) / 64 || Pointer(block, 128, 64) != 0xc0)
                throw new InvalidDataException($"Invalid particle shader list for {name}.");
            var controls = new HashSet<int>();
            var fragments = new HashSet<int>();
            for (var j = 0; j < variations; ++j)
            {
                var program = Pointer(block, 0xc0 + 64 * j + 16, 56);
                if (Int(block, program) != 2)
                    throw new InvalidDataException($"Unsupported particle shader program for {name}.");
                for (var slot = 8; slot <= 48; slot += 8)
                {
                    if (BinaryPrimitives.ReadInt64LittleEndian(block[(program + slot)..]) == 0) continue;
                    var stage = Pointer(block, program + slot, 36);
                    var control = Pointer(block, stage + 8, 0x878);
                    if (!controls.Add(control)) continue;
                    if (Int(block, stage + 32) != 0 || Int(block, control) != unchecked((int)0x98761234) ||
                        Int(block, control + 8) != (convert ? 16 : 15) || Int(block, control + 20) != 0x878)
                        throw new InvalidDataException($"Unsupported particle shader control for {name}.");
                    // Sword and Shield reject revision 16 at program creation.
                    if (convert) BinaryPrimitives.WriteInt32LittleEndian(block[(control + 8)..], 15);
                    if (slot == 40)
                    {
                        var sizeOfControl = Int(block, stage + 28);
                        var data = Pointer(block, stage + 8, sizeOfControl);
                        if (sizeOfControl < 0x878 || sizeOfControl - Int(block, control + 32) is not (0 or 128))
                            throw new InvalidDataException($"Invalid particle fragment shader for {name}.");
                        if (block.Slice(data + 0x878, sizeOfControl - 0x878).IndexOf("buf13[0]"u8) >= 0)
                        {
                            var length = Int(block, stage + 24);
                            var position = Pointer(block, stage + 16, length);
                            var end = Int(block, control + 0x700);
                            if (length < 0x88 || end < 0x88 || end > length || end % 32 != 0 ||
                                Int(block, position) != 0x12345678)
                                throw new InvalidDataException($"Invalid fragment program for {name}.");
                            if (fragments.Add(position))
                                ConvertColorMultiplier(block.Slice(position + 0x80, end - 0x80), name, convert);
                        }
                    }
                    count++;
                }
            }
        }
        if (count == 0) throw new InvalidDataException($"Missing particle shader stages for {name}.");

        static int Int(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

        static int Pointer(ReadOnlySpan<byte> data, int offset, int length)
        {
            var position = BinaryPrimitives.ReadInt64LittleEndian(data[offset..]);
            if (position <= 0 || position > data.Length - length)
                throw new InvalidDataException("Invalid particle shader offset.");
            return (int)position;
        }
    }

    // The donor renderer supplies brightness and a color filter mode in
    // sysCustomShaderUniformBlock2. These bindings are absent in Sword and
    // Shield. Preserve the RGB result at unit brightness with no filter.
    private static void ConvertColorMultiplier(Span<byte> code, string name, bool convert)
    {
        const ulong brightness = 0x4c68104000070000; // FMUL with c[16][0]
        const ulong unity = 0x3868103f80070000; // FMUL with 1.0
        const ulong filter = 0x4c9807c000170000; // MOV from c[16][4]
        const ulong disabled = 0x5c9807800ff70000; // MOV from the zero register
        var channels = 0;
        // Every 32-byte bundle has a scheduling word and three instructions.
        for (var i = 0; i < code.Length; i += 8)
        {
            if (i % 32 == 0) continue;
            var instruction = BinaryPrimitives.ReadUInt64LittleEndian(code[i..]);
            var op = instruction & ~0xffffUL;
            if (op == (convert ? brightness : unity))
            {
                channels++;
                if (convert)
                    BinaryPrimitives.WriteUInt64LittleEndian(code[i..], unity | (instruction & 0xffff));
            }
            else if (op == filter && convert)
                BinaryPrimitives.WriteUInt64LittleEndian(code[i..], disabled | (instruction & 0xff));
            else if (!convert && op is brightness or filter)
                throw new InvalidDataException($"Unconverted particle color for {name}.");
        }
        if (channels < 3)
            throw new InvalidDataException($"Unsupported particle color for {name}.");
    }
}
