// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // Fillet Away gets one stat event per successful boost. Arm a single
    // payment on the user at the move check, then consume it on the first
    // boost. Bit 6 of the shared battle byte leaves Nightmare and the
    // faint counter intact. All three events can fail without taking HP.
    // Use the same rounded cost for the failure check and successful payment.
    // Both paths rejoin the game's original HP and fainting logic.
    private static int CheckHalfHp(BattleCode code) => code.Emit(0x8870C8,
        0xF81D0FF5u, 0xA9014FF4u, 0xA9027BFDu, 0x910083FDu,
        0x2A0103F4u, Mov(1, 2), 0xAA0003F3u, Call(0x83EB90),
        0x6B34001Fu, If(1, 0x8870DC), 0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60),
        0x39515408u, 0x321A0108u, 0x39115408u,
        Mov(1, 13), 0xAA0003F4u, Call(0x7E12A0), 0x2A0003F5u, Mov(1, 2));

    private static int SpendHalfHp(BattleCode code) => code.Emit(0x887148,
        0xD10143FFu, 0xA9034FF4u, 0xA9047BFDu, 0x910103FDu,
        0x2A0103F4u, Mov(1, 3), 0xAA0003F3u, Call(0x83EB90),
        0x6B34001Fu, If(1, 0x88717C), 0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60),
        0x39515408u, 0x721A011Fu, If(0, 0x88717C), 0x12197908u, 0x39115408u,
        Mov(1, 2));

    private static int RainCharge(BattleCode code) => Attacker(code, code.Emit(0x87EAF4,
        0xAA1303E0u, 0x2A1403E1u, Call(0x83FA30), Call(0x7EC6E0)));

    private static int ElectricCheck(BattleCode code, ushort battler, int resume) =>
        Attacker(code, code.Emit(resume, 0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), Mov(1, 12)), battler);

    private static int Discharge(BattleCode code)
    {
        // Remove only Electric, including a third type from another move.
        // Queue the change through the engine. Skip Burn Up's Fire-specific text.
        const int done = 0x885208;
        var changed = code.Emit(done,
            0x530A3B0Au, 0x53052709u, 0x120012E8u, Mov(11, 18),  // packed type slots and empty type
            Cmp(10, 12), 0x1A8A016Au, Cmp(9, 12), 0x1A890169u, Cmp(8, 12), 0x1A880177u,
            Cmp(10, 18), 0x1A9603F6u, 0x331B1137u, 0x33161157u,
            0xA9007FFFu, Mov(8, 31), 0x390003E8u, 0x910033E0u, Call(0x843E60),
            Mov(8, 1), 0x910003E1u, 0xAA1303E0u, 0x390003F5u, 0x790007F7u,
            0xB90007F6u, 0x390023E8u, Call(0x83F5C0));
        return code.Emit(changed,
            0xD10203FFu, 0xF9001BF9u, 0xA9045FF8u, 0xA90557F6u,
            0xA9064FF4u, 0xA9077BFDu, 0x9101C3FDu,
            0x2A0103F5u, Mov(1, 3), 0xAA0003F3u, Call(0x83EB90),
            0x12001C14u, 0x6B35029Fu, If(1, done),
            0xAA1303E0u, 0x2A1503E1u, Call(0x83EC60), 0xAA0003F6u,
            Call(0x7E2920), 0x2A0003F7u, 0x12003C18u, 0xAA1603E0u, Call(0x7E4A90),
            0x2A0003F6u, Mov(8, 23), 0x910003E1u, 0xAA1303E0u,
            0x390003F5u, 0xB90007E8u, Call(0x83F6F0));
    }
}
