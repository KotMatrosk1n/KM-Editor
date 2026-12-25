// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // Use the same field selector as Haze. The selector is at sp+16 and
    // the active battler IDs are at sp+24. Never walk party storage.
    private static int ForActive(BattleCode code, int callback)
    {
        var finish = code.Emit(0x872F80, 0xA8C257F6u); // restore x22, x21
        var loop = code.Next;
        code.Emit(finish,
            0x910063E8u, 0x38756901u, // w1 = active[x21]
            0xAA1303E0u, 0x2A1403E2u, Call(callback),
            0x110006B5u, 0x6B1602BFu, If(3, loop));
        return Attacker(code, code.Emit(loop,
            0xA9BE57F6u, 0xAA1303E0u, 0x2A1403E1u, Call(0x8416B0),
            0x2A0003E2u, Mov(1, 9), 0x910043E0u, Call(0x7ED700),
            0x910063E2u, 0x910043E1u, 0xAA1303E0u, Call(0x841920),
            0x2A0003F6u, Mov(21, 0), Cmp(0, 0), If(0, finish)));
    }

    // x0 = event, w1 = recipient, w2 = Doodle user. Filter by battle
    // side and let Role Play validate the ability and queue the change.
    private static int Doodle(BattleCode code) => ForActive(code, code.Emit(0x87CEB4,
        0xD101C3FFu, 0xA9035FF8u, 0xA90457F6u, 0xA9054FF4u, 0xA9067BFDu, 0x910183FDu,
        0x2A0103F5u, 0xAA0003F3u, 0x2A0203F4u, Call(0x83ED30),
        0x2A0003F6u, 0xAA1303E0u, 0x2A1403E1u, Call(0x83ED30),
        0x6B0002DFu, If(1, 0x87CF60), 0x2A1503F4u));

    // Keep the marked battler in this move's event work until the native
    // end-of-turn cleanup. Zero means no target, so reserve ID zero with +1.
    private static int Spotlight(BattleCode code) => code.Emit(0x871ACC,
        0xD10183FFu, 0xA90357F6u, 0xA9044FF4u, 0xA9057BFDu, 0x910143FDu,
        0x2A0103F5u, Mov(1, 3), 0xAA0003F3u, Call(0x83EB90),
        0x6B35001Fu, If(1, 0x871AE4), Mov(1, 6), 0xAA1303E0u, Call(0x83EB90),
        Cmp(0, 31), If(2, 0x871AE4), 0x2A0003F5u, // selected battler
        Mov(8, 31), 0x790013E8u, 0x910033F6u, 0xAA1603E0u, Call(0x843E60),
        Mov(2, 0x388), Mov(1, 2), 0xAA1603E0u, 0x390023F5u, Call(0x843F20),
        0xAA1603E0u, 0x2A1503E1u, Call(0x843F60),
        0x910023E1u, 0xAA1303E0u, Call(0x83F640),
        Mov(1, 6), 0x110006A2u);

    // Redirect through Follow Me's ordinary targeting checks, on behalf of
    // the marked Pokemon. A fainted target no longer attracts attacks.
    private static int Redirect(BattleCode code) => code.Emit(0x841350,
        0xA9BE4FF4u, 0xA9017BFDu, 0x910043FDu, 0xAA0003F3u,
        Mov(1, 6), Call(0x83EC30), Cmp(0, 0), If(0, 0x872F80),
        0x51000414u, 0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60),
        0xF100001Fu, If(0, 0x872F80), Mov(1, 13), Call(0x7E12A0),
        Cmp(0, 0), If(0, 0x872F80), 0xAA1303E0u, 0x2A1403E1u,
        Mov(2, 2), Mov(3, 3), 0xA9417BFDu, 0xA8C24FF4u);

    private static int DragonCheer(BattleCode code)
    {
        // Focus Energy's volatile grants two stages. The native critical
        // stage field grants one. Both are part of the battler's reset and
        // Baton Pass state. Prevent either version from stacking with Focus.
        const int end = 0x874570;
        var focus = code.Emit(0x874504, 0x394CFC08u, Cmp(8, 1), If(0, end), Mov(1, 9));
        code.Words.Add((0x874500, 0x2A1603E1, B(0x874500, focus)));

        // Keep the original message and success event for either boost.
        return ForActive(code, code.Emit(0x874524,
            0xD10183FFu, 0xA90357F6u, 0xA9044FF4u, 0xA9057BFDu, 0x910143FDu,
            0x6B02003Fu, If(0, end), // skip the user
            0x2A0103F5u, 0xAA0003F3u, 0x2A0203F4u, Call(0x83ED30),
            0x2A0003F6u, 0xAA1303E0u, 0x2A1403E1u, Call(0x83ED30),
            0x6B0002DFu, If(1, end), 0x2A1503F4u, 0xAA1303E0u,
            0x2A1503E1u, Call(0x83EC60), 0xAA0003F6u, Mov(1, 9), Call(0x7E28F0),
            Cmp(0, 0), If(1, end), 0xAA1603E0u, Call(0x7E3740),
            Cmp(0, 0), If(1, end), 0xAA1603E0u, Mov(1, 15), Call(0x7E29C0),
            Cmp(0, 0), 0xAA1603E0u, If(1, 0x8744FC),
            Mov(1, 1), Call(0x7E3750), 0x910023F5u));
    }

    private static int TidyUp(BattleCode code)
    {
        // Remove each active Substitute with the native break animation.
        // The command consumes a pointer to the battler and a message flag.
        var remove = ForActive(code, code.Emit(0x872F80,
            0xA9BE4FF4u, 0xA9017BFDu, 0x910043FDu, 0xAA0003F3u,
            Call(0x83EC60), 0xAA0003F4u, Call(0x7E55A0), Cmp(0, 0), If(0, 0x872F80),
            0xAA1403E0u, Call(0x7E4200),
            0xD10103FFu, 0xF90007F4u, Mov(8, 1), 0x390043E8u,
            0xF9401260u, Call(0x825A10), 0x910003E1u, 0x910023E2u, Call(0x85FD70),
            0x910103FFu));

        // Use Rapid Spin's mask, once per side. Do not clear screens or
        // terrain. Queue the two boosts through normal stage processing.
        List<Op> ops = [0xAA1303E0u, 0x2A1403E1u, Call(remove), 0xD10183FFu];
        for (ushort side = 0; side <= 1; side++)
            ops.AddRange([0xF90003FFu, 0x390003F4u, Mov(8, side), 0x390007E8u,
                Mov(8, 0xC004), 0x72A10828u, 0xB80023E8u, 0x910003E1u,
                0xAA1303E0u, Call(0x83F7E0)]);
        foreach (ushort stat in new ushort[] { 1, 5 })
            ops.AddRange([0xA9007FFFu, 0xA9017FFFu, 0xA9027FFFu, 0x910093E0u, Call(0x843E60),
                0x390003F4u, 0x39000BF4u, Mov(8, 1), 0x390007E8u, 0x390033E8u, 0x39007BE8u,
                Mov(8, stat), 0xB9000BE8u, 0x910003E1u, 0xAA1303E0u, Call(0x83F400)]);
        ops.AddRange([0x910183FFu, 0xAA1303E0u, Mov(1, 120), Mov(2, 1), Call(0x83EBD0)]);
        return Attacker(code, code.Emit(0x872F80, [.. ops]));
    }

    // Retaliate reads the previous turn from the faint history. For Last
    // Respects use the engine's cumulative count for the user's trainer,
    // including further faints after revival. Cap at 100 before adding one.
    private static int LastRespects(BattleCode code) => Attacker(code, code.Emit(0x840C30,
        0x2A1403E0u, Call(0x7F94E0), 0x2A0003F4u, 0xF9400660u, Call(0x8319B0),
        0x2A1403E1u, Call(0x813360), Mov(8, 100), 0x6B08001Fu, 0x1A883001u,
        0x11000421u, 0xAA1303E0u, 0xA9417BFDu, 0xA8C24FF4u));

    private static int RageFist(BattleCode code)
    {
        // The battler's volatile area ends at +454 and the aligned
        // Substitute HP starts at +456. Use the gap for a saturated battle
        // counter in bits 0..2. Bit 7 belongs to Nightmare. Switching and Baton Pass
        // do not copy this byte, so the count stays with the original user.
        const int create = 0x7DFFB8, hit = 0x85FEBC, resume = hit + 4;
        var init = code.Emit(create + 4, 0x3901F688u, 0x3911569Fu);
        code.Words.Add((create, 0x3901F688u, B(create, init)));

        // Single and spread attacks meet here, once per individual hit.
        // Exclude Substitute damage and zero HP loss.
        var count = code.Emit(resume,
            0xAA0203F3u, 0x39408668u, Cmp(8, 0), If(1, resume),
            0xB9401E68u, Cmp(8, 0), If(0, resume),
            0xF9400669u, 0x39515528u, 0x1200090Au, Cmp(10, 6), If(2, resume),
            0x11000508u, 0x39115528u);
        code.Words.Add((hit, 0xAA0203F3u, B(hit, count)));

        return Attacker(code, code.Emit(0x840C30,
            0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), 0x39515401u, 0x12000821u, Cmp(1, 6),
            Mov(8, 6), 0x1A883021u, 0x11000421u, 0xAA1303E0u, 0xA9417BFDu, 0xA8C24FF4u));
    }
}
