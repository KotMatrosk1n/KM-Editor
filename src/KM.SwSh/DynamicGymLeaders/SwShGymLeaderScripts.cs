// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using KM.Formats.SwSh;
using KM.SwSh.TrainerWhiteout;
using Instruction = KM.Formats.SwSh.SwShAmxInstruction;

namespace KM.SwSh.DynamicGymLeaders;

internal sealed record GymRoute(bool Stow, bool Shield)
{
    public string Scene => Stow ? "0940" : "1230";
    public string Bank => Stow ? "0950" : "1230";
    public string Desk => Stow ? (Shield ? "0961" : "0960") : (Shield ? "1250" : "1240");
    public string AwayMission => Stow ? (Shield ? "0970" : "0980") : (Shield ? "1241" : "1251");
    public string AwayBattle => Stow ? (Shield ? "0990" : "1000") : (Shield ? "1242" : "1252");
    public int FirstCard => Stow ? 10 : 16;
    public string MenuKey(int index) => $"main_event_{Bank}_gym_choice_{index + 1}";
    public string NameKey(int index) => $"leader{(Stow ? 4 : 7) + index}_01";
}

internal static class SwShGymLeaderScripts
{
    private static readonly IReadOnlyDictionary<string, string> ScriptHashes = new Dictionary<string, string>
    {
        ["0960"] = "C8A090B797C54C3CBD0CDA409D75370550C38B567E50A59A538B92AA0D69BDD0",
        ["0961"] = "3F3B92BC25B2FDD439DF255080C718C52800B8AC88C1FFCE460507C399B757F7",
        ["0970"] = "FD66C2AEBCDECFF2420549B815C0C825194F5F27098CFBF55DF8B968434E0860",
        ["0980"] = "0B62BD392B505AEE4AB24A20F614A585AE0CACDF0550DB8B1169ADC7263DD05E",
        ["1230"] = "327B3C39937206213758DB6BA12E72C887A0F810A7156E7329D7358218F184E4",
        ["1240"] = "329525130DEB24D5645F8A54E9C87D4BD8FE7F949F406F6F70658C0C2BD849EB",
        ["1241"] = "D90AB254352E9FF2DA2BBB7099E249E79161823CDEA4A6E0A016FEA4C6E6CCC0",
        ["1250"] = "6AF975C728AA5363A84820E6F0F66DF9330A6694696D678F6BBC066915326525",
        ["1251"] = "A07FFD98D6B71DE96681F64D797FEFB6CBC8578023B4E8AE91A7287A5485CE98"
    };

    public static string PathFor(string id) => $"romfs/bin/script/amx/main_event_{id}.amx";

    public static SwShAmxDocument Original(string id, byte[] bytes)
    {
        var hash = ScriptHashes.TryGetValue(id, out var known) ? known :
            SwShTrainerWhiteoutCatalog.ScriptHashes[Path.GetFileName(PathFor(id))];
        if (Convert.ToHexString(SHA256.HashData(bytes)) != hash)
            throw new InvalidDataException("Unsupported Gym event script.");
        return SwShAmxDocument.Parse(bytes);
    }

    private const int LoadLocal = 164, StoreLocal = 177, PushSmall = 188, Stack = 191, Equal = 201;
    private const int Constant = 11, PushConstant = 39, Call = 49, Jump = 51, IfZero = 53, IfNonzero = 54;
    private const int Nop = 134, Native = 135;
    private static long Hash(string key) => unchecked((long)SwShGfPackFile.HashFnv1a64(key));
    private static Instruction Op(int opcode, params long[] args) => Instruction.CreateLiteral(opcode, args);
    private static Instruction Push(int value) => Op(PushSmall, value);
    private static Instruction Branch(int opcode, Instruction to) => Instruction.CreateBranch(opcode, to);

    // These scripts also contain trainer battles. Their original trainer IDs and
    // battle calls are unchanged, even when our menu extends the code section.
    internal static byte[]? SharedTrainerScript(string fileName, byte[] vanilla)
    {
        if (fileName == "main_event_0940.amx")
            return Ask(new GymRoute(true, false), Original("0940", vanilla));
        GymRoute? route = fileName switch
        {
            "main_event_0990.amx" => new(true, true),
            "main_event_1000.amx" => new(true, false),
            "main_event_1242.amx" => new(false, true),
            "main_event_1252.amx" => new(false, false),
            _ => null
        };
        return route is null ? null : ReturnToLobby(route, Original(route.AwayBattle, vanilla), true);
    }

    public static byte[] Ask(GymRoute route, SwShAmxDocument original)
    {
        var a = original.CreateAssembler();
        Instruction At(int cell) => a.GetInstructionAtOriginalCell(cell);
        Instruction Invoke(string name, int bytes) => Op(Native, a.GetOrAddNative(name), bytes);
        var stow = route.Stow;
        var close = stow ? 6375 : 5316;
        var slot = stow ? -32 : -24;
        var menu = new List<Instruction>();

        // Opal speaks from the secondary 0950 bank loaded by 0940. Hop's
        // Circhester menu uses the script's own 1230 bank.
        var messageBank = stow ? 1 : 0;
        for (var index = 0; index < 2; index++)
        {
            var wait = Invoke("MsgWinLoadWait_", 0);
            var add = Push(messageBank);
            menu.AddRange([Invoke("MsgWinEmpty_", 0), wait, Op(Equal, 1), Branch(IfNonzero, add),
                Push(1), Push(8), Branch(Call, At(1)), Branch(Jump, wait),
                add, Op(PushConstant, Hash(route.MenuKey(index))), Push(index), Push(0), Invoke("ListMenuAdd_", 32)]);
        }

        // Allocate the existing name and card locals early. Keep the choice in the card
        // local until both selectors finish. No persistent work or extra save data.
        var accepted = Op(StoreLocal, slot);
        menu.AddRange([Push(0), Push(1), Push(0), Push(0), Push(1), Invoke("ListMenuStart_Seq", 40),
            Push(12), Invoke("TempWorkGet", 8), Branch(IfZero, accepted), Op(Equal, 1), Branch(IfZero, menu[0]),
            Op(Constant, 1), accepted, Push(0), Branch(Call, At(stow ? 1315 : 1009)), Branch(Jump, At(close + 2))]);
        a.ReplaceWith(At(close - 1), Op(Stack, -16));
        a.ReplaceWith(At(close), Branch(Jump, menu[0]));
        foreach (var cell in stow ? new[] { 6385, 6393 } : [5388, 5396])
            a.ReplaceWith(At(cell), Op(Nop));

        if (!stow)
        {
            // Hop names the Gym type before handing over the card. His actor still
            // follows the edition's own lobby.
            a.ReplaceWith(At(5344), Op(LoadLocal, slot), Op(Nop), Op(Nop));
            a.ReplaceWith(At(5347), Op(Equal, 0));
        }

        // Keep every original cell address stable for other trainer script edits.
        // Consume the selector's two arguments and byte count just as retn would.
        void Select(int cell, long first, long second)
        {
            var pop = Op(Stack, 24);
            var zero = Op(Constant, first);
            var resume = At(cell + 2);
            menu.AddRange([pop, Op(LoadLocal, slot), Branch(IfZero, zero), Op(Constant, second),
                Branch(Jump, resume), zero, Branch(Jump, resume)]);
            a.ReplaceWith(At(cell), Branch(Jump, pop));
        }
        Select(stow ? 6390 : 5393, Hash(route.NameKey(0)), Hash(route.NameKey(1)));
        Select(stow ? 6397 : 5400, route.FirstCard, route.FirstCard + 2);
        a.InsertAfter(a.Instructions[^1], menu.ToArray());
        return Verify(a);
    }

    public static byte[] Route(GymRoute route, SwShAmxDocument desk, SwShAmxDocument other)
    {
        var a = desk.CreateAssembler();
        var start = route.Stow ? 4680 : 4973;
        var normal = a.GetInstructionAtOriginalCell(start);
        var end = a.GetInstructionAtOriginalCell(start + 13);
        var getCard = a.GetOrAddNative("GetNpcLicenseCardFlag");
        var home = route.FirstCard + (route.Shield ? 2 : 0);
        var away = route.FirstCard + (route.Shield ? 0 : 2);
        // Old saves with neither or both cards retain the original route.
        var block = new List<Instruction>
        {
            Push(away), Op(Native, getCard, 8), Branch(IfZero, normal),
            Push(home), Op(Native, getCard, 8), Branch(IfNonzero, normal)
        };
        // Import the complete argument list, including retry map, mission callback,
        // entry coordinates and mission type. The shared clear flag selects retries.
        foreach (var i in other.Instructions.Where(i => i.OriginalCell >= start && i.OriginalCell < start + 13))
            block.Add(Op(i.Opcode, i.Operands.Select(o => o.LiteralValue).ToArray()));
        block.Add(Branch(Jump, end));
        a.InsertBefore(normal, block.ToArray());
        return Verify(a);
    }

    public static byte[] ReturnToLobby(GymRoute route, SwShAmxDocument original, bool battle)
    {
        var town = route.Stow ? "t0501" : "t0701";
        var callbacks = route.Stow
            ? (Sword: 0x7432C1BF1365409FUL, Shield: 0x1A6754F1340A640AUL)
            : (Sword: 0x77BD1849E750CFF9UL, Shield: 0xCE9153662FC8D926UL);
        var map = new Dictionary<long, long>();
        void Pair(long sword, long shield) => map.Add(route.Shield ? sword : shield, route.Shield ? shield : sword);
        Pair(unchecked((long)callbacks.Sword), unchecked((long)callbacks.Shield));
        Pair(Hash($"a_{town}_g0101"), Hash($"a_{town}_g0201"));
        Pair(Hash($"z_{town}_g0101"), Hash($"z_{town}_g0201"));
        Pair(Hash($"z_{town}_g0101_STOPS01"), Hash($"z_{town}_g0201_STOPS01"));
        var a = original.CreateAssembler();
        var count = 0;
        foreach (var instruction in original.Instructions)
        for (var index = 0; index < instruction.Operands.Count; index++)
        {
            var operand = instruction.Operands[index];
            if (operand.Kind != SwShAmxOperandKind.Literal || !map.TryGetValue(operand.LiteralValue, out var replacement))
                continue;
            a.ReplaceLiteralOperand(a.GetInstructionAtOriginalCell(instruction.OriginalCell!.Value),
                index, operand.LiteralValue, replacement);
            count++;
        }
        if (count != (battle ? 10 : 3)) throw new InvalidDataException("Unexpected Gym return script.");
        return Verify(a);
    }

    private static byte[] Verify(SwShAmxAssembler assembler)
    {
        var bytes = assembler.Assemble();
        _ = SwShAmxDocument.Parse(bytes);
        return bytes;
    }
}
