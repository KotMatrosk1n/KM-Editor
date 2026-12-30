// SPDX-License-Identifier: GPL-3.0-only

namespace KM.Formats.Executable;

public sealed partial class BattleEffectsPatch
{
    private readonly Dictionary<string, ChanceSite> chanceSites;

    // Change the individual ability's percentage argument, never the shared roll.
    // Galar uses a logical immediate for 30. Restore that exact instruction at default.
    private readonly record struct ChanceSite(int Address, int Register, int Default = 30, bool Logical = false)
    {
        private uint Original => Logical ? 0x321F0FE0u | (uint)Register : Mov(Register, Default);

        public uint Encode(int rate) => rate is < 0 or > 100 ? throw Conflict() :
            rate == Default ? Original : Mov(Register, rate);

        // Decode verifies the complete instruction by re-encoding before accepting the image.
        public int Decode(uint word) => word == Original ? Default : (int)(word >> 5 & 65535);
    }

    private static readonly Dictionary<string, ChanceSite> GalarChances = new()
    {
        ["stench"] = new(0x891CCC, 2, 10),
        ["static"] = new(0x88D6FC, 4, Logical: true),
        ["effectSpore"] = new(0x88D998, 4, Logical: true),
        ["poisonPoint"] = new(0x88D5AC, 4, Logical: true),
        ["flameBody"] = new(0x88D76C, 4, Logical: true),
        ["cuteCharm"] = new(0x88D87C, 4, Logical: true),
        ["shedSkin"] = new(0x88D1D0, 0, 33),
        ["cursedBody"] = new(0x89265C, 0, Logical: true),
        ["healer"] = new(0x892FA8, 0, Logical: true),
        ["harvest"] = new(0x895040, 0, 50),
        ["poisonTouch"] = new(0x8938A0, 0, Logical: true),
        ["quickDraw"] = new(0x897058, 0, Logical: true),
    };

    private static readonly Dictionary<string, ChanceSite> PaldeaChances = new()
    {
        ["stench"] = new(0x2D130D4, 9, 10),
        ["static"] = new(0x2852794, 1),
        ["effectSpore"] = new(0x2852C30, 1),
        ["poisonPoint"] = new(0x28526A0, 1),
        ["flameBody"] = new(0x2852884, 1),
        ["cuteCharm"] = new(0x2852A44, 1),
        ["shedSkin"] = new(0x285236C, 1, 33),
        ["cursedBody"] = new(0x2856CDC, 1),
        ["healer"] = new(0x285764C, 1),
        ["harvest"] = new(0x28592C0, 1, 50),
        ["poisonTouch"] = new(0x2857EA0, 1),
        ["quickDraw"] = new(0x285A940, 1),
        ["toxicChain"] = new(0x2D15F8C, 1),
    };
}
