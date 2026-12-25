// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // The byte after the six battle counters at 0x361 is padding in both
    // supported builds. Keep it in the battler instead of global memory.
    // [1:0] Syrup Bomb turns, [2] Salt Cure, [7:3] Syrup Bomb user.
    private static int ResidualHit(BattleCode code, bool syrup)
    {
        const int done = 0x872F80;
        var commit = code.Emit(done, 0x390D9C08u);
        var set = syrup
            ? code.Emit(commit, 0x7200051Fu, If(1, done), 0x331D1288u, 0x32000508u)
            : code.Emit(commit, 0x321E0108u);
        return Attacker(code, code.Emit(set,
            0xAA1303E0u, Mov(1, 0x4D), Call(0x83EB90), Cmp(0, 0), If(1, done), // Substitute
            0xAA1303E0u, Mov(1, 4), Call(0x83EB90),
            0x2A0003E1u, 0xAA1303E0u, Call(0x83EC60), 0x394D9C08u));
    }

    private static int Nightmare(BattleCode code)
    {
        // The same sleep test as Dream Eater includes Comatose. Refuse
        // a duplicate or an awake target before setting the flag on hit.
        var fail = code.Emit(0x872F80, 0xAA1303E0u, Mov(1, 71), Mov(2, 1), Call(0x83EBD0));
        var check = Attacker(code, code.Emit(0x872F80,
            0xAA1303E0u, Mov(1, 4), Call(0x83EB90), 0x2A0003E1u, 0xAA1303E0u, Call(0x83EC60),
            0x39515408u, 0x7219011Fu, If(1, fail),
            Mov(1, 1), Call(0x7E1920), Cmp(0, 0), If(0, fail)));
        var apply = Attacker(code, code.Emit(0x872F80,
            0xAA1303E0u, Mov(1, 77), Call(0x83EB90), Cmp(0, 0), If(1, 0x872F80),
            // Event 199 uses the selected target (6), unlike the
            // per-defender validity check (4) in event 55.
            0xAA1303E0u, Mov(1, 6), Call(0x83EB90), 0x2A0003E1u, 0xAA1303E0u, Call(0x83EC60),
            0x39515408u, 0x32190108u, 0x39115408u,
            // The custom flag alone queues no status event. Announce the
            // selected target using the game's localized Nightmare line.
            0xD10183FFu, Mov(8, 31), 0x790013E8u, 0x910033E0u, Call(0x843E60),
            0xAA1303E0u, Mov(1, 6), Call(0x83EB90), 0x390023E0u,
            Mov(2, 0x1B4), Mov(1, 2), 0x910033E0u, Call(0x843F20),
            0x910033E0u, 0x394023E1u, Call(0x843F60),
            0x910023E1u, 0xAA1303E0u, Call(0x83F640), 0x910183FFu,
            0xAA1303E0u, Mov(1, 120), Mov(2, 1), Call(0x83EBD0)));
        return code.Register((34, 0x870D50), (55, check), (199, apply));
    }

    private static void ResidualTurn(BattleCode code)
    {
        // Reset on initialization and both switch paths, including Baton Pass.
        void Clear(int site, uint prior, uint clear)
        {
            var reset = code.Emit(site + 4, prior, clear,
                0x3951566Au, 0x1200194Au, 0x3911566Au);
            code.Words.Add((site, prior, B(site, reset)));
        }
        var initialize = code.Emit(0x7E02F4, 0xF901B69Fu, 0x390D9E9Fu);
        code.Words.Add((0x7E02F0, 0xF901B69Fu, B(0x7E02F0, initialize)));
        // Clear on status cure, even if sleep is reapplied in the same turn.
        Clear(0x7E3980, 0xF9005260, 0x3907EA7Fu);
        Clear(0x7E3C80, 0xF9005260, 0x3907EA7Fu);
        Clear(0x7E3FC0, 0x7900013F, 0x390D9E7Fu);
        Clear(0x7E4434, 0x7900013F, 0x390D9E7Fu);

        // After the end-of-turn callbacks for a single active battler,
        // enqueue damage and stat stages through the game's effect queue.
        const int site = 0x82CB00;
        const uint restore = 0xF9400AA0;
        var exit = code.Emit(site + 4, restore);
        var done = code.Emit(exit, 0x910303FFu);
        var syrup = code.Emit(done,
            0x394D9E68u, 0x7200051Fu, If(0, done),
            0x51000508u, 0x390D9E68u,
            0xA9057FFFu, 0xA9067FFFu, 0xB90073FFu,
            0x9101D3E0u, Call(0x843E60),
            0x394D9E68u, 0x53037D08u, 0x390143E8u, 0x39014BF4u,
            Mov(8, 1), 0x390147E8u, 0x390193E8u,
            Mov(8, 5), 0xB9005BE8u, Mov(8, 255), 0x390173E8u,
            0x910003E0u, 0x910143E1u, Call(0x83F400));
        int Damage(int next) => code.Emit(next,
            0xAA1303E0u, Mov(2, 1), Call(0x7EC2F0), // max HP / divisor, minimum 1
            0xA9057FFFu, 0x7900A7E0u,
            Mov(8, 31), 0x390143E8u, 0x390147F4u, 0x390157E8u,
            Mov(8, 0x505), 0x7900BBE8u, 0x910183E0u, Call(0x843E60),
            0x910003E0u, 0x910143E1u, Call(0x83F190));
        var wake = code.Emit(syrup, 0x39515668u, 0x12001908u, 0x39115668u);
        var nightmare = code.Emit(Damage(syrup),
            0x39515668u, 0x7219011Fu, If(0, syrup),
            0xAA1303E0u, Mov(1, 1), Call(0x7E1920), Cmp(0, 0), If(0, wake), Mov(1, 4));
        var damage = Damage(nightmare);
        var quarter = code.Emit(damage, Mov(1, 4));
        var start = code.Emit(damage,
            Cmp(19, 149), If(1, exit), Cmp(20, 31), If(2, exit),
            // Use the same dispatch context layout as the native callbacks.
            0xF9400AA8u, 0xD10303FFu, 0xAD400500u, 0x3DC00902u,
            0xAD0007E0u, 0x3D800BE2u, 0xF9001BE8u,
            0xF9403909u, 0xA903FFE9u,
            0x910003E0u, 0x2A1403E1u, Call(0x83EC60),
            0xAA0003F3u, 0x394D9C08u, 0x721E011Fu, If(0, nightmare),
            Mov(1, 8), Call(0x7E29C0), Cmp(0, 0), If(1, quarter), // Steel
            0xAA1303E0u, Mov(1, 10), Call(0x7E29C0), Cmp(0, 0), If(1, quarter), // Water
            Mov(1, 8));
        code.Words.Add((site, restore, B(site, start)));
    }
}
