// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using KM.Formats.SwSh;
using Instruction = KM.Formats.SwSh.SwShAmxInstruction;

namespace KM.SwSh.Weatherman;

internal static class SwShWeathermanScript
{
    internal const string Actor = "z_wr0105_WEATHERMAN";
    internal const string HammerlockeActor = "z_wr0134_WEATHERMAN";
    internal const string Path = "romfs/bin/script/amx/campking.amx";
    private const int Price = 5000;
    private const int RequestBase = 0x574D0000;
    private const int Ready = 8765;
    internal static string Key(int index) => $"sub_event_135_weather_{index}";

    internal static byte[] Install(byte[] original, bool includeHammerlocke = true)
    {
        if (Convert.ToHexString(SHA256.HashData(original)) != "7F5BD5A9D802F5B3BC6F7CCF21F0D8B46389FB96D4FE21535E470361F2A2C652")
            throw new InvalidDataException("Unsupported Camping King script.");

        var script = SwShAmxDocument.Parse(original).CreateAssembler();
        Instruction At(int cell) => script.GetInstructionAtOriginalCell(cell);
        static Instruction Op(int opcode, params long[] operands) => Instruction.CreateLiteral(opcode, operands);
        static Instruction Push(int value) => Op(188, value);
        static long Hash(string key) => unchecked((long)SwShGfPackFile.HashFnv1a64(key));
        static Instruction Label() => Op(134);
        static Instruction Branch(int opcode, Instruction target) => Instruction.CreateBranch(opcode, target);
        static Instruction Jump(Instruction target) => Branch(51, target);
        static Instruction IfFalse(Instruction target) => Branch(53, target);
        static Instruction IfTrue(Instruction target) => Branch(54, target);
        Instruction Call(int cell) => Branch(49, At(cell));
        Instruction Native(string name, int arguments = 0) => Op(135, script.GetOrAddNative(name), 8 * arguments);
        var sequence = new List<Instruction>();
        void Emit(params Instruction[] instructions) => sequence.AddRange(instructions);

        var cancel = Label();
        var poor = Label();
        var unavailable = Label();
        var finish = Label();
        void Message(int index) => Emit(Op(39, Hash(Key(index))), Push(8), Call(4891));
        void Advance() => Emit(Push(1), Push(8), Call(720));
        void Close() => Emit(Push(0), Call(744));
        void Confirm() => Emit(Push(0), Push(0), Push(1), Push(0), Push(0), Push(0), Push(48), Call(793), IfFalse(cancel));
        void Wait(int frames) => Emit(Push(frames), Push(8), Call(1));
        void WaitForFade()
        {
            var loop = Native("FadeWait_");
            var done = Label();
            Emit(loop, IfTrue(done));
            Wait(1);
            Emit(Jump(loop), done);
        }

        // Stock code already faces the player and saves the actor at frame offset -8.
        // Replay the displaced push for every other actor, including the Camping King.
        var start = Op(191, -8);
        if (includeHammerlocke)
            Emit(Op(164, -8), Op(12, Hash(HammerlockeActor)), Op(95), IfTrue(start));
        Emit(Op(164, -8), Op(12, Hash(Actor)), Op(95), IfTrue(start),
            Op(39, unchecked((long)0xD86C9390DB0C6A76UL)), Jump(At(4930)), start);
        Message(1);
        Advance();
        Message(2);
        Confirm();
        Message(3);

        // The field menu cannot safely hold nine rows. Keep navigation separate
        // from the weather IDs so neither page can accidentally charge for Back.
        var first = Label();
        var second = Label();
        var choose = Label();
        const int selection = -16;
        // Field weather IDs put Intense Sun after Snow and Snowstorm.
        void Page(int offset, int[] weather, Instruction page, Instruction other, int navigation)
        {
            int count = weather.Length;
            Emit(page);
            for (var row = 0; row <= count; row++)
            {
                var key = row < count ? 10 + offset + row : navigation;
                Emit(Push(0), Op(39, Hash(Key(key))), Push(RequestBase + row), Push(24), Call(750));
            }
            // The stock shortcut sends Back to the last visible option. Leave it off.
            // The marked list uses native cancellation. Only our row IDs map to choices.
            Emit(Push(0), Push(0), Push(0), Push(1), Push(32), Call(779),
                Op(87, -RequestBase), Op(177, selection));
            Emit(Op(201, count), IfTrue(other));
            for (var row = 0; row < count; row++)
            {
                var next = Label();
                Emit(Op(164, selection), Op(201, row), IfFalse(next),
                    Op(164, selection), Op(87, weather[row] - row), Op(177, selection), Jump(choose), next);
            }
            Emit(Jump(cancel));
        }
        Page(0, [0, 1, 2, 3, 6], first, second, 19);
        Page(5, [4, 5, 7, 8], second, first, 20);
        Emit(choose);
        Message(4);
        Confirm();
        // Signed less-than. Check both the balance and the runtime before taking money.
        Emit(Native("GetPocketMoney_"), Op(12, Price), Branch(61, poor));
        Emit(Op(39, RequestBase + 9), Native("GetNowWeather", 1), Op(201, Ready), IfFalse(unavailable));
        Emit(Push(Price), Native("ConsumePocketMoney_", 1));
        Message(5);
        Advance();
        Close();
        Emit(Push(1), Push(0), Op(39, Hash("BLACK")), Push(8), Native("FadeOut_", 4));
        WaitForFade();
        Emit(Op(164, selection), Op(87, RequestBase), Op(36), Native("GetNowWeather", 1));
        Wait(60);
        Emit(Op(39, Hash("BLACK")), Push(8), Native("FadeIn_", 2));
        WaitForFade();
        Message(6);
        Emit(Jump(finish), cancel);
        Message(7);
        Emit(Jump(finish), poor);
        Message(8);
        Emit(Jump(finish), unavailable);
        Message(9);
        Emit(finish);
        Advance();
        Close();
        Emit(Op(191, 8), Jump(At(5094)));
        script.ReplaceWith(At(4928), Jump(sequence[0]));
        script.InsertAfter(script.Instructions[^1], sequence.ToArray());
        return script.Assemble();
    }
}
