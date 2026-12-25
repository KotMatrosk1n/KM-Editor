// SPDX-License-Identifier: GPL-3.0-only
using Google.FlatBuffers;
using KM.Formats.SwSh;
using KM.Formats.ZA.Generated.GameData;
using KM.Formats.ZA.Generated.BattleMoves;
using KM.SwSh.Restoration;

namespace KM.SwSh.MoveRestoration;

// Convert fields by meaning. In particular Z-A is a real-time game and its
// effect numbers do not describe Sword and Shield battle callbacks.
internal sealed class SwShMoveDonor(Func<SwShRestorationDonor, string, byte[]> read)
{
    private const string Table = "avalon/data/waza_array.bin";
    private const SwShRestorationDonor Sv = SwShRestorationDonor.ScarletViolet;
    private const SwShRestorationDonor Za = SwShRestorationDonor.LegendsZA;
    private Dictionary<int, SvMoveData>? scarletViolet;

    public Dictionary<int, string> Text(IEnumerable<int> ids, string language, bool info)
    {
        var output = new Dictionary<int, string>();
        foreach (var group in ids.GroupBy(id => SwShMoveConversion.HasSource(id, Za) ? Za : Sv))
        {
            var path = (group.Key == Za ? "ik_" : "") + $"message/dat/{language}/common/{(info ? "wazainfo" : "wazaname")}.dat";
            var lines = SwShGameTextFile.Parse(read(group.Key, path), 65535).Lines;
            var keys = SwShAhtbFile.Parse(read(group.Key, Path.ChangeExtension(path, "tbl")), 65536).Entries;
            // SV inserts WAZAINFO_851_01 between Tera Blast and Silk Trap. Names
            // and descriptions have separate indices. Accept only exact base keys.
            if (keys.Count != lines.Count && !(keys.Count == lines.Count + 1 &&
                keys[^1].Name.EndsWith("_MAX", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"Mismatched move text keys in {path}.");
            var prefix = info ? "WAZAINFO_" : "WAZANAME_";
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = 0; index < lines.Count; index++)
            {
                var key = keys[index].Name;
                if (key.StartsWith(prefix, StringComparison.Ordinal) && !indices.TryAdd(key, index))
                    throw new InvalidDataException($"Duplicate move text key in {path}.");
            }
            foreach (var id in group)
            {
                if (!indices.TryGetValue(FormattableString.Invariant($"{prefix}{id:D3}"), out var index))
                    throw SwShMoveRestorationFailure.Invalid("sourceText", "missingMoveText", id, $"Missing move {id} in {path}.");
                var text = lines[index].Text;
                if (string.IsNullOrWhiteSpace(text) || text.StartsWith("[~", StringComparison.Ordinal) ||
                    text.Replace("\\n", "", StringComparison.Ordinal).All(c => c == '-' || char.IsWhiteSpace(c)))
                    throw SwShMoveRestorationFailure.Invalid("sourceText", "emptyMoveText", id, $"Empty move {id} in {path}.");
                output.Add(id, text);
            }
        }
        return output;
    }

    internal static string NihilLightInfo(string language) => language switch
    {
        "Spanish" => @"Lanza un potente rayo de luz\ncontra los rivales.",
        "French" => @"Un puissant rayon de lumière\nfrappe les adversaires.",
        "German" => @"Ein mächtiger Lichtstrahl trifft\ndie Gegner.",
        "Italian" => @"Colpisce gli avversari con un\npotente raggio di luce.",
        "JPN" => @"つよい　ひかりを　はなち\nあいてを　こうげきする。",
        "JPN_KANJI" => @"強い　光を　放ち\n相手を　攻撃する。",
        "Korean" => "강력한 빛을 쏘아 상대를 공격한다.",
        "Simp_Chinese" => "释放强烈的光束攻击对手。",
        "Trad_Chinese" => "釋放強烈的光束攻擊對手。",
        _ => @"A powerful beam of light strikes\nopposing targets.",
    };

    public SwShMoveDataRecord ConvertMove(int id, uint version)
    {
        try
        {
            var move = id == 920 ? ReadZa(version) : ReadSv(id, version);
            if (move.MoveId != id || move.Core.Type > 17 || move.Core.Category > 2 ||
                move.Core.Accuracy > 101 || move.Core.PP is 0 or > 64 || move.Targeting.RawTarget > 14 ||
                move.Targeting.HitMax > 10 || move.Targeting.HitMin > move.Targeting.HitMax ||
                move.StatChanges.Any(s => s.Stat > 8 || s.Stage is < -6 or > 6 || s.Percent > 100))
                throw new InvalidDataException($"Incompatible donor move {id}.");
            return move;
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException($"Invalid donor table for move {id}.", ex);
        }
    }

    private Dictionary<int, SvMoveData> LoadSv()
    {
        var table = SvMoveDataArray.GetRootAsSvMoveDataArray(new ByteBuffer(read(Sv, Table)));
        if (table.ValuesLength is < 920 or > 4096) throw new InvalidDataException("Expected an updated Scarlet or Violet move table.");
        var result = new Dictionary<int, SvMoveData>();
        for (var i = 0; i < table.ValuesLength; i++)
        {
            if (table.Values(i) is { MoveId: >= 827 and <= 919 } v && !result.TryAdd(v.MoveId, v))
                throw new InvalidDataException($"Duplicate Scarlet or Violet move {v.MoveId}.");
        }
        return result;
    }

    // Table-driven moves only. A familiar effect sequence alone does not
    // imply that the new ID has an entry in the native move factory.
    internal static bool HasNativeMechanics(int id) => id is
        828 or 831 or 832 or 834 or 836 or 837 or 838 or 840 or 841 or 842 or 843 or
        851 or 855 or 856 or 857 or 858 or 859 or 862 or 865 or 869 or 870 or 871 or 872 or 884 or 885 or 886 or
        887 or 888 or 890 or 891 or >= 895 and <= 900 or 902 or 904 or 906 or 910 or 911 or 917 or 919 ||
        SwShMoveTablePatcher.BattleSequence(id) != null;

    private SwShMoveDataRecord ReadSv(int id, uint version)
    {
        scarletViolet ??= LoadSv();
        if (!scarletViolet.TryGetValue(id, out var v) || !v.CanUseMove)
            throw new InvalidDataException($"Scarlet or Violet move {id} is missing or disabled.");

        var f = v.Inflict ?? default;
        var s = v.StatChanges ?? default;
        // The Gen 8 dispatch table uses different indices for these
        // operations. Keep the actual effects, hit counts and stages from the donor.
        ushort sequence = id switch
        {
            827 when v.EffectSequence == 442 && v.Quality == 4 && (ushort)f.Condition == 47 &&
                f.Chance == 50 && f.TurnMin == 2 && f.TurnMax == 4 => 36,
            830 when v.EffectSequence == 443 && v.Quality == 0 => 0,
            845 when v.EffectSequence == 444 && v.Quality == 0 => 0,
            848 when v.EffectSequence == 447 && (ushort)f.Condition == 4 && f.Chance == 20 => 4,
            // No Tera, Commander, Ogerpon masks or Paldean Tauros form
            // mechanics exist here. Use the ordinary, untransformed attack.
            851 when v.EffectSequence == 450 && v.Type == 0 && v.Category == 2 => 0,
            849 when v.EffectSequence == 445 && v.Quality == 13 && v.RawTarget == 6 &&
                v.RawHealing == 25 && v.FlagHeal => 0,
            850 when v.EffectSequence == 449 && v.Quality == 2 && v.RawTarget == 7 &&
                (byte)s.Stat1 == 3 && (byte)s.Stat2 == 4 && s.Stat1Stage == 1 && s.Stat2Stage == 1 &&
                s.Stat1Chance == 100 && s.Stat2Chance == 100 => 211,
            852 or 908 when v.EffectSequence == 451 && v.RawTarget == 7 && v.Quality == 13 => 355,
            854 when v.EffectSequence == 452 && v.Quality == 0 && v.Power == 50 => 0,
            856 when v.EffectSequence == 453 && (byte)s.Stat1 == 0 => 0,
            862 when v.EffectSequence == 456 && v.Quality == 0 && v.Power == 120 => 0,
            861 when v.EffectSequence == 455 && v.Quality == 0 => 0,
            864 when v.EffectSequence == 458 && v.Quality == 4 && (ushort)f.Condition == 46 &&
                f.Chance == 100 && f.TurnMin == 0 && f.TurnMax == 0 => 0,
            903 when v.EffectSequence == 20 && v.Quality == 4 && (ushort)f.Condition == 48 &&
                f.Chance == 100 && f.TurnMin == 4 && f.TurnMax == 4 => 0,
            867 when v.EffectSequence == 460 && v.Quality == 13 && v.RawTarget == 3 => 178,
            868 when v.EffectSequence == 472 && v.Quality == 2 && v.RawHealing == 0 &&
                (byte)s.Stat1 == 1 && (byte)s.Stat2 == 3 && (byte)s.Stat3 == 5 &&
                s.Stat1Stage == 2 && s.Stat2Stage == 2 && s.Stat3Stage == 2 => 290,
            873 when v.EffectSequence == 461 && v.Type == 0 => 186,
            874 when v.EffectSequence == 473 && v.Quality == 7 && (byte)s.Stat1 == 3 &&
                s.Stat1Stage == -1 && s.Stat1Chance == 100 => 204,
            875 when v.EffectSequence == 474 && v.Quality == 0 => 0,
            876 when v.EffectSequence == 475 && v.Type == 10 && v.Quality == 0 => 0,
            878 or 879 when v.EffectSequence == 476 && v.Quality == 0 => 0,
            887 or 910 when v.EffectSequence == 223 && !v.FlagProtect => 0,
            881 when v.EffectSequence == 463 && v.Quality == 10 && v.RawTarget == 10 => 0,
            883 when v.EffectSequence == 465 && v.Quality == 10 && v.RawTarget == 10 => 0,
            880 when v.EffectSequence == 462 && v.Quality == 13 && v.RawTarget == 7 => 127,
            882 when v.EffectSequence == 464 && v.Quality == 13 && v.RawTarget == 7 => 258,
            889 when v.EffectSequence == 466 && v.Quality == 0 && v.Power == 50 => 0,
            892 when v.EffectSequence == 467 && v.Type == 12 && v.Quality == 0 => 397,
            893 or 901 when v.EffectSequence == 468 && v.Quality == 0 => 0,
            913 when v.EffectSequence == 478 && v.Quality == 2 && v.RawTarget == 6 &&
                (byte)s.Stat1 == 8 && s.Stat1Stage == 1 && s.Stat1Chance == 100 => 47,
            914 when v.EffectSequence == 49 && (ushort)f.Condition == 6 && f.Chance == 100 => 76,
            918 when v.EffectSequence == 103 && v.Priority == 3 && v.Flinch == 100 => 31,
            905 when v.EffectSequence == 0 && v.FlagCharge && v.Type == 12 => 0,
            894 when v.EffectSequence == 469 && v.RawTarget == 13 => 227,
            904 when v.EffectSequence == 461 && v.Type == 11 && v.CritStage == 1 => 0,
            858 when v.EffectSequence == 470 && v.Quality == 2 && v.Category == 0 &&
                (byte)s.Stat1 == 1 && (byte)s.Stat2 == 2 && s.Stat1Stage == 2 && s.Stat2Stage == -2 &&
                s.Stat1Chance == 100 && s.Stat2Chance == 100 => 205,
            860 when v.EffectSequence == 454 && v.Quality == 0 && v.HitMin == 10 && v.HitMax == 10 => 0,
            865 when v.EffectSequence == 471 && v.Quality == 0 && v.HitMin == 3 && v.HitMax == 3 => 44,
            866 when v.EffectSequence == 459 && v.Quality == 4 && (ushort)f.Condition == 5 &&
                f.Chance == 100 && f.TurnMin == 0 && f.TurnMax == 0 => 129,
            890 when v.EffectSequence == 477 && v.Quality == 7 && v.Category == 2 &&
                (byte)s.Stat1 == 2 && (byte)s.Stat2 == 4 && s.Stat1Stage == -1 && s.Stat2Stage == -1 &&
                s.Stat1Chance == 100 && s.Stat2Chance == 100 => 229,
            // The secondary status hook preserves the native drain path.
            902 when v.EffectSequence == 3 && v.Quality == 8 && v.Recoil == 50 &&
                (ushort)f.Condition == 4 && f.Chance == 20 => 3,
            // Malignant Chain has the damaging, badly poisoning effect of
            // Poison Fang, without Toxic's poison-type accuracy override.
            919 when v.EffectSequence == 33 && v.Quality == 4 && (ushort)f.Condition == 5 &&
                f.Chance == 50 && f.TurnMin == 15 && f.TurnMax == 15 => 202,
            827 or 830 or 845 or 848 or 851 or 856 or 858 or 860 or 861 or 862 or 865 or 866 or 867 or 873 or 874 or 875 or
                854 or 864 or 880 or 881 or 883 or 882 or 889 or 903 or 913 or
                849 or 850 or 852 or 868 or 876 or 878 or 879 or 887 or 890 or 892 or 893 or 894 or 901 or 902 or 904 or 905 or 908 or 910 or 914 or 918 or 919 => throw new InvalidDataException($"Unrecognized move effect for move {id}."),
            _ => v.EffectSequence
        };
        // Handled by the hit and end-of-turn callbacks. Clear the donor-only
        // conditions so the base engine cannot process them a second time.
        bool residual = id is 864 or 903;
        // Never drop a status or dispatch a Gen 9 callback in the Gen 8 engine.
        if (SwShMoveTablePatcher.BattleSequence(id) is { } expected &&
            (sequence != expected || (id == 835 && v.RawHealing != -50)))
            throw new InvalidDataException($"Unrecognized battle effect for move {id}.");
        if (!HasNativeMechanics(id) || ((ushort)f.Condition is 46 or 47 or 48 && id != 827 && !residual) || sequence > 441)
            throw new InvalidDataException($"Move {id} requires a battle routine unavailable in Sword and Shield.");
        return new(version, v.MoveId, true,
            new(v.Type, id switch { 856 or 864 or 903 => (byte)0, 881 or 883 or 913 => (byte)13, _ => v.Quality }, v.Category, v.Power, v.Accuracy, v.Pp, v.Priority, (sbyte)v.CritStage,
                MaxPower(v.Type, v.Category, v.Power, v.HitMin, v.HitMax)),
            new(id is 881 or 883 ? (byte)7 : v.RawTarget, v.HitMin, v.HitMax, residual ? default : f.TurnMin, residual ? default : f.TurnMax),
            new(id is 827 or 864 or 903 ? ushort.MaxValue : (ushort)f.Condition, residual ? default : f.Chance, residual ? default : f.TurnMode, v.Flinch, sequence, v.Recoil,
                // Chloroblast's half-HP cost is already handled by the battle callback.
                id == 835 ? (sbyte)0 : v.RawHealing),
            // Stat 8 means every stat here. Dragon Cheer's critical rate is applied by its handler.
            id == 913 ? [new(1, 0, 0, 0), new(2, 0, 0, 0), new(3, 0, 0, 0)] :
            [new(1, (byte)s.Stat1, s.Stat1Stage, s.Stat1Chance), new(2, (byte)s.Stat2, s.Stat2Stage, s.Stat2Chance),
                new(3, (byte)s.Stat3, s.Stat3Stage, s.Stat3Chance)],
            new(v.FlagMakesContact, v.FlagCharge, v.FlagRecharge, v.FlagProtect, v.FlagReflectable, v.FlagSnatch,
                v.FlagMirror, v.FlagPunch, v.FlagSound, v.FlagGravity, v.FlagDefrost, v.FlagDistanceTriple,
                v.FlagHeal, id == 849 || v.FlagIgnoreSubstitute, v.FlagFailSkyBattle,
                id == 849 || v.FlagAnimateAlly, v.FlagDance, v.FlagMetronome));
    }

    private SwShMoveDataRecord ReadZa(uint version)
    {
        var table = ZaMoveDataArray.GetRootAsZaMoveDataArray(new ByteBuffer(read(Za, Table)));
        if (table.ValuesLength is < 1 or > 4096) throw new InvalidDataException("Expected a Z-A move table.");
        ZaMoveData? found = null;
        for (var i = 0; i < table.ValuesLength; i++)
        {
            if (table.Values(i) is not { MoveId: 920 } row) continue;
            if (found.HasValue) throw new InvalidDataException("Duplicate Z-A move 920.");
            found = row;
        }
        if (found is not { CanUseMove: true } v) throw new InvalidDataException("Z-A move 920 is missing or disabled.");
        // The common table is not authoritative for Z-A damage.
        var battle = ZaBattleMoveParameterArray.GetRootAsZaBattleMoveParameterArray(new ByteBuffer(
            read(Za, "param_ai/data/battle/personal_waza_param/personal_waza_param_array.bin")));
        if (battle.ValuesLength is < 1 or > 4096) throw new InvalidDataException("Invalid Z-A battle move table.");
        ZaBattleMoveParameter? primary = null;
        for (var i = 0; i < battle.ValuesLength; i++)
        {
            if (battle.Values(i) is not { } group || group.RootLength is < 0 or > 4096)
                throw new InvalidDataException("Invalid Z-A battle move group.");
            for (var j = 0; j < group.RootLength; j++)
            {
                if (group.Root(j) is not { MoveId: 920, VariantType: 0 } row) continue;
                if (primary.HasValue) throw new InvalidDataException("Duplicate Z-A battle move 920.");
                primary = row;
            }
        }
        if (primary is not { Power: > 0, DamageType: 2, ConditionId: 0 } runtime)
            throw new InvalidDataException("Missing or incompatible Z-A battle move 920.");
        return new(version, v.MoveId, true,
            new(runtime.Type, v.Quality, runtime.DamageType, runtime.Power, v.Accuracy, v.Pp, v.Priority, (sbyte)runtime.CriticalRank,
                MaxPower(runtime.Type, runtime.DamageType, runtime.Power, 0, 0)),
            new(v.RawTarget, 0, 0, 0, 0), new(0, 0, 0, v.Flinch, 0, v.Recoil, 0),
            [new(1, 0, 0, 0), new(2, 0, 0, 0), new(3, 0, 0, 0)],
            new(v.FlagMakesContact, v.FlagCharge, v.FlagRecharge, v.FlagProtect, v.FlagReflectable, v.FlagSnatch,
                v.FlagMirror, v.FlagPunch, v.FlagSound, v.FlagGravity, v.FlagDefrost, v.FlagDistanceTriple,
                v.FlagHeal, v.FlagIgnoreSubstitute, v.FlagFailSkyBattle, v.FlagAnimateAlly, v.FlagDance, v.FlagMetronome));
    }

    internal static byte MaxPower(byte type, byte category, int power, int min, int max)
    {
        if (category == 0) return 0;
        var reduced = type is 1 or 3;
        var hits = min == max ? Math.Max(1, min) : 3;
        return (byte)((power * hits) switch
        {
            <= 40 => reduced ? 70 : 90, <= 50 => reduced ? 75 : 100,
            <= 60 => reduced ? 80 : 110, <= 70 => reduced ? 85 : 120,
            <= 100 => reduced ? 90 : 130, <= 140 => reduced ? 95 : 140,
            _ => reduced ? 100 : 150,
        });
    }
}
