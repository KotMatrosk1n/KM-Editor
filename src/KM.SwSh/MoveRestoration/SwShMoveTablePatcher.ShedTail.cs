// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    private static int CheckShedTail(BattleCode code)
    {
        var fail = code.Emit(0x872F80, 0xAA1303E0u, Mov(1, 39), Call(0x83EBE0));
        // Before paying, require a reserve, no active substitute and more
        // than half the user's maximum HP, rounded up.
        return Attacker(code, code.Emit(0x872F80,
            0xAA1303E0u, 0x2A1403E1u, Call(0x83EF30), Cmp(0, 0), If(0, fail),
            0xAA1303E0u, Call(0x83EFB0), Cmp(0, 0), If(1, fail),
            0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), 0xAA0003F3u,
            Call(0x7E55A0), Cmp(0, 0), If(1, fail),
            0xAA1303E0u, Mov(1, 13), Call(0x7E12A0), 0x2A0003F4u,
            0xAA1303E0u, Mov(1, 15), Call(0x7E12A0),
            0x11000400u, 0x6B40069Fu, If(9, fail)), 2);
    }

    private static int ShedTail(BattleCode code)
    {
        // Only an outgoing Shed Tail user has the sentinel (source 31,
        // no residual turns). The normal switch paths reset this byte.
        const int site = 0x7E47D4;
        const uint original = 0xB942B428;
        var normal = code.Emit(site + 4, original);
        var transfer = code.Emit(0x7E48CC,
            0x394D9C28u, Cmp(8, 248), If(1, normal),
            0xAA0103F3u, 0x910AD035u, 0x390D9C3Fu,
            0x7948AC28u, 0x7908AC08u);
        code.Words.Add((site, original, B(site, transfer)));

        // Ask the switch handler first. The charge and 1/4 HP substitute
        // are different amounts. Reuse the native HP request and the
        // successful Baton Pass exit, skipping its stat/volatile copies.
        const int done = 0x87D2E8;
        var pay = code.Emit(0x887150,
            0xD10143FFu, 0xA9034FF4u, 0xA9047BFDu, 0x910103FDu,
            0xAA0003F3u, 0x2A0103F4u, Call(0x83EC60), Mov(1, 15), Call(0x7E12A0),
            0x11000400u, 0x53017C00u);
        return code.Emit(0x87D288,
            0xD10203FFu, 0xF9002BF5u, 0xA9064FF4u, 0xA9077BFDu,
            0x9101C3FDu, 0x2A0103F4u, 0xAA0003F3u, Mov(1, 3), Call(0x83EB90),
            0x6B34001Fu, If(1, done),
            Mov(8, 4), 0xAA1303E0u, 0x2A1403E1u, 0x390033FFu, 0x390003F4u, 0xF80043E8u,
            Call(0x83EE50), 0x390007E0u, 0x910003E1u, 0xAA1303E0u, Call(0x83FAE0),
            Cmp(0, 0), If(0, done),
            0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), 0xAA0003F5u,
            Mov(1, 4), Mov(2, 1), Call(0x7EC2F0), 0x7908AEA0u,
            Mov(8, 248), 0x390D9EA8u, 0xAA1303E0u, 0x2A1403E1u, Call(pay));
    }
}
