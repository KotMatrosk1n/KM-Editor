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

    // Bind each offset to the entire source table. Never search and replace every
    // use of a flag. The other progress and victory conditions remain untouched.
    internal static int[] Identify(string path, byte[] source, byte[] effective)
    {
        var digest = path == Distortion ? "C572C775492337D9A555A23E97F1E09DB4E82945782D66B63D8A7316896A4F75"
            : "EFBF0F022C2A3807CDEC0D6B1CE20E4457D341B448B1B16DA7853B0F43956DFD";
        if (Convert.ToHexString(SHA256.HashData(source)) != digest)
            throw new InvalidDataException($"Unsupported event table in {path}.");
        for (int i = 0; i < (path == Distortion ? 3 : 9); i++)
        {
            int[] access = path == Distortion ? [i, 0, 0] : [0, i / 3, i % 3];
            if (effective.AsSpan().SequenceEqual(Apply(path, source, access))) return access;
        }
        throw new InvalidDataException($"An existing mod changes {path}. Its changes cannot be overwritten.");
    }

    internal static byte[] Apply(string path, byte[] bytes, int[] access)
    {
        int[] offsets = [384, 125192, 122936];
        for (int i = 0; i < 3; ++i)
        {
            if (access[i] == 0 || (path == Distortion) != (i == 0)) continue;
            int site = offsets[i];
            var condition = new ActivationConditionParam().__assign(checked(site + ReadInt32LittleEndian(bytes.AsSpan(site))), new ByteBuffer(bytes));
            if (condition.Condition != "flag_condition" || condition.Op != 1 || condition.ParamLength != 1 ||
                condition.Param(0) != ZaGiftCards.Flag(ZaGiftCards.Events[i])) throw new InvalidDataException("Unexpected event condition.");
            bool open = access[i] == 1;
            var builder = new FlatBufferBuilder(64);
            var parameter = ActivationConditionParam.CreateActivationConditionParam(builder,
                builder.CreateString(open ? "force_condition" : "never_condition"), open ? 0 : 1);
            builder.Finish(parameter.Value);
            byte[] tail = builder.SizedByteArray();
            int target = checked(bytes.Length + ReadInt32LittleEndian(tail) - site);
            bytes = [.. bytes, .. tail];
            WriteInt32LittleEndian(bytes.AsSpan(site), target);
        }
        return bytes;
    }
}
