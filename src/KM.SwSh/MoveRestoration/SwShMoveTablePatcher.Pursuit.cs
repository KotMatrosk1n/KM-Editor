// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // The native action list has already resolved the chosen position to
    // a battler ID at +13. Look up that battler rather than any switching
    // opponent. Only pending party withdrawals use action kind 3.
    private static int Pursuit(BattleCode code)
    {
        // Preserve the order within the bracket, including speed and ties.
        // Switches use bracket 5. A normal attack uses bracket 1. Never
        // promote Max Moves or an action that has already been processed.
        const int sort = 0x8AB688;
        const uint readKey = 0xB9401BE8u;
        var normal = code.Emit(sort + 4, readKey);
        var check = code.Emit(sort + 4,
            0xB9400AC9u, Cmp(9, 1), If(1, normal),
            0xB94012C9u, Cmp(9, 228), If(1, normal),
            0x394166C9u, Cmp(9, 0), If(1, normal),
            readKey, 0x53166109u, Cmp(9, 1), If(1, normal),
            0xAA1603E0u, Call(0x846B90), Cmp(0, 228), If(1, normal),
            0x394036C1u, 0xAA1303E0u, Mov(2, 1), Mov(3, 1),
            Call(0x846280), 0xF100001Fu, If(0, normal),
            0xB9400809u, Cmp(9, 3), If(1, normal),
            0x39416409u, Cmp(9, 0), If(1, normal),
            readKey, Mov(9, 6), 0x330A0928u);
        code.Words.Add((sort, readKey, B(sort, check)));

        // Recheck the actual target during power calculation. A redirection,
        // fainted target or completed switch cannot grant the damage bonus.
        return Attacker(code, code.Emit(0x872F80,
            Mov(1, 4), 0xAA1303E0u, Call(0x83EB90),
            0x2A0003E1u, 0xAA1303E0u, Mov(2, 1), Mov(3, 1), Call(0x83EEA0),
            0xF100001Fu, If(0, 0x872F80),
            0xB9400809u, Cmp(9, 3), If(1, 0x872F80),
            0x39416409u, Cmp(9, 0), If(1, 0x872F80),
            Mov(1, 0x34), Mov(2, 8192), 0xAA1303E0u, Call(0x83EBF0)));
    }
}
