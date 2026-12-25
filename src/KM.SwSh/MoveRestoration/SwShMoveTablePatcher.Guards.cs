// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    private static int DamageRatio(BattleCode code, ushort ratio) => code.Emit(0x872F80,
        Mov(1, 0x38), Mov(2, ratio), 0xAA1303E0u, Call(0x83EBF0));

    // Ordinary Water damage already includes the 1/2 sunlight modifier.
    // Adjust at the damage event to get 3/2 without changing other attacks.
    private static int SunDamage(BattleCode code) => Attacker(code, code.Emit(DamageRatio(code, 12288),
        0xAA1303E0u, 0x2A1403E1u, Call(0x83FA30), Call(0x7EC6C0), Cmp(0, 1), If(1, 0x872F80)));

    // The engine's effectiveness classifier collapses all positive stages
    // to 2, so even a double weakness only receives one 4/3 multiplier.
    private static int SuperEffectiveDamage(BattleCode code) => Attacker(code, code.Emit(DamageRatio(code, 5461),
        Mov(1, 0x3D), 0xAA1303E0u, Call(0x83EB90), Call(0x7EC8F0), Cmp(0, 2), If(1, 0x872F80)));

    private static int Guard(BattleCode code, bool burn)
    {
        // Damage-only shield. Both contact events must agree, including
        // the deferred path which clears the pending contact bit.
        var contact = burn ? BurnOnContact(code) : SlowOnContact(code);
        var deferred = code.Emit(0x882FDC,
            0xA9BE4FF4u, 0xA9017BFDu, 0x910043FDu, 0x2A0103F4u,
            Mov(1, 1), 0xAA0003F3u, Call(0x83EC30), Cmp(0, 0), If(0, 0x882FF4),
            0xAA1303E0u, 0x2A1403E1u, Call(contact));
        return code.Register((3, 0x878080), (34, 0x878190), (35, 0x878260),
            (199, 0x882EF0), (204, contact), (94, 0x8784C0), (70, 0x882F80),
            (99, deferred), (148, 0x878550));
    }

    // Check who protected and whether the attack actually made contact.
    private static int OnContact(BattleCode code, int body, int done, int frame)
    {
        var offset = (uint)(frame - 32) / 8;
        return code.Emit(body,
            0xD10003FFu | ((uint)frame << 10), 0xA9004FF4u | (offset << 15),
            0xA9017BFDu + (offset << 15), 0x910003FDu | ((uint)(frame - 16) << 10),
            0x2A0103F4u, Mov(1, 4), 0xAA0003F3u, Call(0x83EB90),
            0x6B34001Fu, If(1, done), Mov(1, 0x63), 0xAA1303E0u,
            Call(0x83EB90), Cmp(0, 0), If(0, done));
    }

    private static int BurnOnContact(BattleCode code) =>
        OnContact(code, code.Emit(0x884120,
            Mov(8, 0x1F1F), 0x910063E0u, 0xA9007FFFu, 0xB90013FFu, 0x790003E8u, Mov(8, 1),
            0xB90017E8u, Call(0x843E60), Mov(0, 4)), 0x884158, 0x60);

    private static int SlowOnContact(BattleCode code) =>
        OnContact(code, code.Emit(0x883098,
            Mov(8, 31), 0xA900FFFFu, 0xA901FFFFu, 0x790053FFu,
            0x390023E8u, 0x9100B3E0u, Call(0x843E60), 0x390023F4u,
            Mov(20, 1), Mov(1, 3), 0xAA1303E0u, 0x390027F4u, Call(0x83EB90),
            Mov(8, 0x3FF), 0x39002BE0u, 0x910023E1u, 0x79002BE8u, Mov(8, 0x101),
            0xAA1303E0u, Mov(9, 5), 0xB90013E9u), 0x8830A4, 0x70);
}
