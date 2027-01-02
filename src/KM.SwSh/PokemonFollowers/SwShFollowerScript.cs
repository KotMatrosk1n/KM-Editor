// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using KM.SwSh.FpsPatch;

namespace KM.SwSh.PokemonFollowers;

internal static class SwShFollowerScript
{
    // Retiming must preserve the installed behavior. Only the follower
    // workflow can update it along with the matching field resources.
    internal enum Revision { Current, Previous, Legacy, LegacyFixed }

    internal static bool TrySeparate(byte[] vanilla, byte[] current, out byte[] timing) =>
        TrySeparate(vanilla, current, out timing, out _);

    internal static bool TrySeparate(byte[] vanilla, byte[] current, out byte[] timing, out Revision revision)
    {
        revision = Revision.Current;
        timing = current;
        // ConvertScript pins the complete 1.3.2 input before using any offsets.
        var fast = SwShFpsFieldAnimationPatcher.ConvertScript(vanilla);
        if (current.AsSpan().SequenceEqual(vanilla) || current.AsSpan().SequenceEqual(fast))
            return true;

        foreach (var version in Enum.GetValues<Revision>())
        {
            using var child = OpenScript(version);
            foreach (var candidate in new[] { vanilla, fast })
            {
                // The FPS conversion changes the length of the base script.
                // Followers add five instructions and the stripped prototype.
                if (current.Length != candidate.Length + 20 + child.Length) continue;
                child.Position = 0;
                if (!current.AsSpan().SequenceEqual(Install(candidate, candidate == fast, child))) continue;
                timing = candidate;
                revision = version;
                return true;
            }
        }
        return false;
    }

    private static Stream OpenScript(Revision revision)
    {
        var name = revision == Revision.Current ? "Follower" : revision.ToString();
        return typeof(SwShFollowerScript).Assembly.GetManifestResourceStream($"KM.SwSh.PokemonFollowers.{name}.luac")
            ?? throw new InvalidDataException("The follower behavior is missing.");
    }

    internal static byte[] Install(byte[] timing, bool fast, Revision revision = Revision.Current)
    {
        using var child = OpenScript(revision);
        return Install(timing, fast, child);
    }

    private static byte[] Install(byte[] timing, bool fast, Stream child)
    {
        // Append our stripped Lua 5.3 prototype to the root. The FPS changes
        // are inside existing children. Neither root offset moves until insertion.
        const int countAt = 46, childrenAt = 18600, debugBytes = 12;
        const int instructions = 3506, children = 499;
        const int insert = countAt + 4 + (instructions - 2) * 4;
        if (BinaryPrimitives.ReadInt32LittleEndian(timing.AsSpan(countAt)) != instructions
            || BinaryPrimitives.ReadInt32LittleEndian(timing.AsSpan(childrenAt)) != children)
            throw new InvalidDataException("Unexpected field script layout.");

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(timing.AsSpan(0, countAt));
        writer.Write(instructions + 5);
        writer.Write(timing.AsSpan(countAt + 4, insert - countAt - 4));
        // The last call has returned. Use its dead registers before RETURN R9.
        writer.Write(0x007CD5AC); // CLOSURE R86 child 499
        writer.Write(0x1E8015C0); // MOVE R87 R61 (turearuki class)
        writer.Write(0x00001605); // GETUPVAL R88 _ENV
        writer.Write(fast ? 0x00801643 : 0x00001643); // LOADBOOL R89
        writer.Write(0x020055A4); // CALL R86 4 1
        writer.Write(timing.AsSpan(insert, childrenAt - insert));
        writer.Write(children + 1);
        writer.Write(timing.AsSpan((childrenAt + 4)..^debugBytes));
        child.CopyTo(output);
        writer.Write(timing.AsSpan(^debugBytes..));
        return output.ToArray();
    }
}
