// SPDX-License-Identifier: GPL-3.0-only

using Google.FlatBuffers;
using KM.Formats.ZA.Generated.Field.PokemonSpawner;
using System.Security.Cryptography;
using static System.Buffers.Binary.BinaryPrimitives;

namespace KM.ZA.MysteryGifts;

internal static class ZaGiftEvents
{
    internal const string Distortion = "world/ik_data/field/dimension/dimension_unique_lottery/dimension_unique_lottery/dimension_unique_lottery_array.bin";
    internal const string Missions = "ik_event/bin/quest/sub_quest.bin";

    // Indices follow ZaGiftCards.Events. A distortion has no side mission.
    private static readonly int[] FlagSites = [384, 125192, 122936];
    private static readonly int[] PhaseSites = [0, 125292, 123036];
    private static readonly byte[][] Flags = [[], Condition("force_condition", 0), Condition("never_condition", 1)];
    private static readonly Dictionary<string, byte[]> Completions = ZaGiftProgress.Missions
        .ToDictionary(x => x.Key, x => Condition("work_condition", 5, x.Value.WorkName));

    // Accept only our exact output for the known source table. Read changed
    // conditions in append order, then verify every byte, including the pointers.
    internal static (int[] Access, string?[] Starts) Identify(string path, byte[] source, byte[] effective)
    {
        var digest = path == Distortion ? "C572C775492337D9A555A23E97F1E09DB4E82945782D66B63D8A7316896A4F75"
            : "EFBF0F022C2A3807CDEC0D6B1CE20E4457D341B448B1B16DA7853B0F43956DFD";
        if (Convert.ToHexString(SHA256.HashData(source)) != digest)
            throw new InvalidDataException($"Unsupported event table in {path}.");

        var access = new int[3];
        var starts = new string?[3];
        int cursor = source.Length;
        if (effective.Length < cursor) throw Conflict();
        for (int i = 0; i < access.Length; ++i)
        {
            if ((path == Distortion) != (i == 0) || !Changed(FlagSites[i])) continue;
            int mode = Array.FindIndex(Flags, 1, tail => effective.AsSpan(cursor).StartsWith(tail));
            if (mode < 0) throw Conflict();
            access[i] = mode;
            cursor += Flags[mode].Length;
        }
        if (path == Missions)
        {
            for (int i = 1; i < starts.Length; ++i)
            {
                if (!Changed(PhaseSites[i])) continue;
                var match = Completions.FirstOrDefault(x => effective.AsSpan(cursor).StartsWith(x.Value));
                if (match.Key == null) throw Conflict();
                starts[i] = match.Key;
                cursor += match.Value.Length;
            }
        }
        if (cursor != effective.Length || !effective.AsSpan().SequenceEqual(Apply(path, source, access, starts)))
            throw Conflict();
        return (access, starts);

        bool Changed(int site) => ReadInt32LittleEndian(source.AsSpan(site)) != ReadInt32LittleEndian(effective.AsSpan(site));
        InvalidDataException Conflict() => new($"An existing mod changes {path}. Its changes cannot be overwritten.");
    }

    internal static byte[] Apply(string path, byte[] bytes, int[] access, string?[] starts)
    {
        // Keep the original flag patches first for compatibility with existing projects.
        for (int i = 0; i < access.Length; ++i)
        {
            if (access[i] == 0 || (path == Distortion) != (i == 0)) continue;
            Replace(FlagSites[i], "flag_condition", 1, ZaGiftCards.Flag(ZaGiftCards.Events[i]), Flags[access[i]]);
        }
        if (path == Missions)
        {
            for (int i = 1; i < starts.Length; ++i)
                if (starts[i] is { } mission)
                    Replace(PhaseSites[i], "phase_condition", 5, "100000", Completions[mission]);
        }
        return bytes;

        void Replace(int site, string expected, int op, string value, byte[] tail)
        {
            var condition = new ActivationConditionParam().__assign(checked(site + ReadInt32LittleEndian(bytes.AsSpan(site))), new ByteBuffer(bytes));
            if (condition.Condition != expected || condition.Op != op || condition.ParamLength != 1 || condition.Param(0) != value)
                throw new InvalidDataException("Unexpected event condition.");
            int target = checked(bytes.Length + ReadInt32LittleEndian(tail) - site);
            bytes = [.. bytes, .. tail];
            WriteInt32LittleEndian(bytes.AsSpan(site), target);
        }
    }

    private static byte[] Condition(string kind, int op, string? work = null)
    {
        var builder = new FlatBufferBuilder(128);
        // The native quest tables use work >= 255 for a completed mission.
        var parameters = work == null ? default : ActivationConditionParam.CreateParamVector(builder,
            [builder.CreateString(work), builder.CreateString("255")]);
        var condition = ActivationConditionParam.CreateActivationConditionParam(builder, builder.CreateString(kind), op, parameters);
        builder.Finish(condition.Value);
        return builder.SizedByteArray();
    }
}
