// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;

namespace KM.Formats.Executable;

public sealed record BattleEffects(
    int SereneGrace = 2, bool LoadedDice = false,
    IReadOnlyDictionary<int, int>? WeatherPower = null, IReadOnlyDictionary<int, int>? WeatherAccuracy = null,
    int[]? LauncherMoves = null,
    bool PetalDanceConfusion = true, bool OutrageConfusion = true,
    IReadOnlyDictionary<string, int>? AbilityChances = null, IReadOnlyDictionary<int, int>? ItemTypes = null)
{
    // Heal Pulse has its own effect. Only the damage list belongs here.
    public static int[] StandardLauncher => [352, 396, 399, 406, 618, 805];
}

public sealed partial class BattleEffectsPatch
{
    private sealed record Fragment(int Address, uint First, uint Second = 0, uint Link = 0);
    private sealed record Hook(int Site, uint Original, uint Branch, Fragment[] Body);

    private readonly bool galar;
    private readonly bool za;
    private readonly string build;
    private readonly int table;
    private readonly int stride;
    private const uint Ret = 0xD65F03C0;
    private const int Petal = 0x5DE6C8;
    private const int Rage = 0x5DE1B0;
    private int Grace => galar ? GalarGrace.Site : 0x2D122A4;
    // Three 32-bit records per slot after RET. Paldea uses two disjoint runs.
    // Each weather halfword holds the weather mask above the percent or points.
    private const int ItemStart = 342;
    private const int SlotCount = ItemStart + 18;
    private int Slot(int index) => galar ? 0xA82774 + index * 16 :
        index < 256 ? 0x2D16C74 + index * 32 : 0x2D0E174 + (index - 256) * 32;
    private Hook[] ItemHooks => galar ? GalarItems : [PaldeaItem];

    private bool ValidWeather(int value) => (value & 255) is > 0 and <= 100 &&
        value >> 8 > 0 && value >> 8 <= (galar ? 255 : 127);

    // Only items whose held effect uses the game's permanent type multiplier.
    public static int DefaultType(int id, bool galar) => id switch
    {
        222 => 6, 233 => 8, 237 => 4, 238 => 5, 239 => 11, 240 => 16, 241 => 1,
        242 => 12, 243 => 10, 244 => 2, 245 => 3, 246 => 14, 247 => 7, 248 => 13,
        249 => 9, 250 => 15, 251 => 0, 644 => 17,
        254 or 317 when galar => 10, 314 when galar => 13, 315 when galar => 5,
        318 when galar => 11, 2401 when !galar => 17,
        >= 298 and <= 313 => ((ReadOnlySpan<byte>)[9, 10, 12, 11, 14, 1, 3, 4, 2, 13, 6, 5, 7, 15, 16, 8])[id - 298],
        _ => -1,
    };

    private static int ItemId(int index) => index switch
    {
        < 30 => 222 + index, 30 => 254, < 52 => 267 + index, 52 => 644, _ => 2401,
    };
    private bool ValidTypes(int id, int mask) => DefaultType(id, galar) >= 0 &&
        mask > 0 && mask < (1 << (galar ? 18 : 19));

    private Hook Launcher => galar ? GalarLauncher : PaldeaLauncher;

    public BattleEffectsPatch(string game)
    {
        build = game switch
        {
            "Sword" => "A3B75BCD3311385AEED67FBEEB79CBB7BF02F471",
            "Shield" => "A16802625E7826BF83B6F9708E475B912A9AB7DF",
            "Scarlet" => "421C5411B487EB4D049DD065FEC9547773E8E598",
            "Violet" => "709BFD66115298640155FCC4979DBA151C7CC79A",
            "ZA" => "B1F12FD919EAE86AB8A978317677E64BCE443D1F",
            _ => throw new InvalidDataException("Battle effects are unavailable for this game."),
        };
        galar = game is "Sword" or "Shield";
        za = game == "ZA";
        chanceSites = za ? [] : galar ? GalarChances : PaldeaChances;
        // One word per 32 move IDs, in the alignment space after each return.
        table = galar ? 0xA83E04 : 0x314B124;
        stride = galar ? 16 : 80;
    }

    public IEnumerable<int> ReservedWords => Encode(new()).Keys;

    private static InvalidDataException Conflict() =>
        new("The battle effects in exefs/main do not match a supported game or a complete KM Editor change.");

    private static uint Word(byte[] text, int at) =>
        at < 0 || at > text.Length - 4 ? throw Conflict() : BinaryPrimitives.ReadUInt32LittleEndian(text.AsSpan(at));

    private static uint Mov(int reg, int value) => 0x52800000u | (uint)(value << 5 | reg);

    private Dictionary<int, uint> Encode(BattleEffects effects)
    {
        var words = new Dictionary<int, uint>();
        if (za)
        {
            if (effects with { PetalDanceConfusion = true, OutrageConfusion = true } != new BattleEffects())
                throw Conflict();
            words.Add(Petal, effects.PetalDanceConfusion ? 0x540002A0u : 0x54FFB6A0);
            words.Add(Rage, effects.OutrageConfusion ? 0x54002B60u : 0x54FFDF60);
            return words;
        }
        if (effects.SereneGrace is < 1 or > 3 ||
            galar && effects.LoadedDice || !effects.PetalDanceConfusion || !effects.OutrageConfusion)
            throw Conflict();

        void Install(Hook hook, bool enabled)
        {
            words.Add(hook.Site, enabled ? hook.Branch : hook.Original);
            foreach (var f in hook.Body)
            {
                words.Add(f.Address, enabled ? f.First : 0);
                words.Add(f.Address + 4, enabled ? f.Second : 0);
                words.Add(f.Address + 8, enabled ? f.Link : 0);
            }
        }
        void LauncherMask(int[] ids)
        {
            for (var i = 0; i < 32; i++) words.Add(table + i * stride, 0);
            foreach (var id in ids)
            {
                if (id is <= 0 or >= 1024) throw Conflict();
                var at = table + (id >> 5) * stride;
                var bit = 1u << (id & 31);
                if ((words[at] & bit) != 0) throw Conflict();
                words[at] |= bit;
            }
        }

        if (effects.AbilityChances?.Keys.Any(key => !chanceSites.ContainsKey(key)) == true) throw Conflict();
        foreach (var (key, site) in chanceSites)
            words.Add(site.Address, site.Encode(effects.AbilityChances?.GetValueOrDefault(key, site.Default) ?? site.Default));

        var launcher = effects.LauncherMoves ?? BattleEffects.StandardLauncher;
        var customize = !launcher.Order().SequenceEqual(BattleEffects.StandardLauncher);
        Install(Launcher, customize);
        LauncherMask(customize ? launcher : []);
        for (var i = 0; i < SlotCount; i++)
            for (var j = 0; j < 3; j++)
                words.Add(Slot(i) + j * 4, 0);
        void Weather(IReadOnlyDictionary<int, int>? values, int shift)
        {
            if (values is null) return;
            foreach (var (id, value) in values)
            {
                if (id is <= 0 or >= 1024 || !ValidWeather(value)) throw Conflict();
                words[Slot(id / 3) + id % 3 * 4] |= (uint)value << shift;
            }
        }
        Weather(effects.WeatherPower, 0);
        Weather(effects.WeatherAccuracy, 16);
        if (effects.ItemTypes is not null)
        {
            foreach (var (id, mask) in effects.ItemTypes)
            {
                if (!ValidTypes(id, mask) || mask == (1 << DefaultType(id, galar))) throw Conflict();
                var index = id switch { 644 => 52, 2401 => 53, 254 => 30, >= 298 => id - 267, _ => id - 222 };
                words[Slot(ItemStart + index / 3) + index % 3 * 4] = (uint)mask;
            }
        }
        foreach (var hook in ItemHooks) Install(hook, effects.ItemTypes?.Count > 0);
        var power = effects.WeatherPower?.Count > 0;
        var accuracy = effects.WeatherAccuracy?.Count > 0;
        if (galar)
        {
            Install(GalarPower, power);
            Install(GalarAccuracy, accuracy);
            Install(GalarGrace, effects.SereneGrace == 3);
            if (effects.SereneGrace == 1) words[Grace] = 0x53003C02; // uxth w2,w0
        }
        else
        {
            Install(PaldeaWeather, power || accuracy);
            words.Add(Grace, effects.SereneGrace switch
            {
                1 => 0x2A0A03EA, // mov w10,w10
                2 => 0x531F794A,
                _ => 0x0B0A054A, // add w10,w10,w10,lsl #1
            });
            words.Add(0x284C778, effects.LoadedDice ? 0x528000A8u : 0x71000D1F);
            words.Add(0x284C77C, effects.LoadedDice ? 0x14000006u : 0x540000C8);
        }
        return words;
    }

    public BattleEffects Decode(NsoFile image)
    {
        if (image.Text.Header.MemoryOffset != 0 || !image.BuildId.AsSpan(0, 20).SequenceEqual(Convert.FromHexString(build)) ||
            image.BuildId.AsSpan(20).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("Battle effects require Sword or Shield 1.3.2, Scarlet or Violet 4.0.0, or Legends Z-A 2.0.2.");
        var text = image.Text.DecompressedData;
        uint At(int offset) => Word(text, offset);
        int[] LauncherMask() => Enumerable.Range(1, 1023)
            .Where(i => (At(table + (i >> 5) * stride) & (1u << (i & 31))) != 0).ToArray();

        BattleEffects value;
        if (za)
            value = new(PetalDanceConfusion: At(Petal) == 0x540002A0, OutrageConfusion: At(Rage) == 0x54002B60);
        else
        {
            for (var i = 0; i < 32; i++)
                if (At(table + i * stride - 4) != Ret) throw Conflict();
            foreach (var hook in galar
                ? (Hook[])[GalarLauncher, GalarGrace, GalarPower, GalarAccuracy, .. GalarItems]
                : new[] { PaldeaLauncher, PaldeaWeather, PaldeaItem })
                foreach (var f in hook.Body)
                    if (At(f.Address - 4) != Ret) throw Conflict();

            var power = new Dictionary<int, int>();
            var accuracy = new Dictionary<int, int>();
            var types = new Dictionary<int, int>();
            for (var i = 0; i < SlotCount; i++)
            {
                var slot = Slot(i);
                if (At(slot - 4) != Ret) throw Conflict();
                for (var j = 0; j < 3; j++)
                {
                    var word = At(slot + j * 4);
                    if (word == 0) continue;
                    if (i >= ItemStart)
                    {
                        types.Add(ItemId((i - ItemStart) * 3 + j), (int)word);
                        continue;
                    }
                    var id = i * 3 + j;
                    if ((word & 65535) != 0) power.Add(id, (int)(word & 65535));
                    if (word >> 16 != 0) accuracy.Add(id, (int)(word >> 16));
                }
            }
            value = new(
                At(Grace) == (galar ? GalarGrace.Original : 0x531F794A) ? 2 :
                    At(Grace) == (galar ? GalarGrace.Branch : 0x0B0A054A) ? 3 : 1,
                !galar && At(0x284C778) == 0x528000A8,
                power, accuracy, At(Launcher.Site) == Launcher.Original ? BattleEffects.StandardLauncher : LauncherMask(),
                AbilityChances: chanceSites.ToDictionary(p => p.Key, p => p.Value.Decode(At(p.Value.Address))),
                ItemTypes: types);
        }
        // Never authorize a partial hook, a noncanonical mask or stray padding.
        foreach (var (at, expected) in Encode(value))
            if (At(at) != expected) throw Conflict();
        return value;
    }

    public BattleEffects Read(byte[] bytes) => Decode(NsoFile.Inspect(bytes));

    public byte[] Apply(byte[] bytes, Func<BattleEffects, BattleEffects> update) => Prepare(bytes, update)();

    // Keep the validated image within one Apply. A deferred batch may supply
    // a newer in-memory executable, in which case no output is built here.
    public Func<byte[]> Prepare(byte[] bytes, Func<BattleEffects, BattleEffects> update)
    {
        var image = NsoFile.Parse(bytes);
        var next = update(Decode(image));
        return () => Write(image, next);
    }

    private byte[] Write(NsoFile image, BattleEffects value)
    {
        var text = image.Text.DecompressedData.ToArray();
        foreach (var (at, word) in Encode(value))
            BinaryPrimitives.WriteUInt32LittleEndian(text.AsSpan(at), word);
        return image.Write(textDecompressedData: text);
    }

    public bool Normalize(ref byte[] bytes)
    {
        var image = NsoFile.Inspect(bytes);
        var defaults = Encode(new());
        if (defaults.All(pair => Word(image.Text.DecompressedData, pair.Key) == pair.Value)) return false;
        _ = Decode(image);
        bytes = Write(NsoFile.Parse(bytes), new());
        return true;
    }
}
