// SPDX-License-Identifier: GPL-3.0-only

using KM.Formats.ZA;
using KM.ZA.Data;

namespace KM.ZA.MysteryGifts;

internal static class ZaGiftProgress
{
    internal static readonly IReadOnlyDictionary<string, (ZaMissionDescriptor Mission, ulong Work, string WorkName)> Missions = Build();

    internal static Dictionary<string, string> Titles(ZaTextLabelLookup names) =>
        Missions.ToDictionary(pair => pair.Key, pair => names.MissionTitle(pair.Value.Mission));

    private static Dictionary<string, (ZaMissionDescriptor, ulong, string)> Build()
    {
        // Work names from the 2.0.2 quest tables, indexed by displayed mission number.
        // The table order differs from the mission order, especially in chapter 7.
        string[] main =
        [
            "01_01", "01_02", "02_01", "02_02", "03_01", "03_02", "03_03",
            "03_04", "03_05", "04_01", "04_02", "04_03", "04_04", "04_05",
            "05_00", "05_02", "05_03", "05_04", "05_01", "06_01", "06_02",
            "06_03", "06_04", "06_05", "07_00", "07_01", "07_02", "07_03",
            "07_04", "07_05", "08_01", "08_02", "08_03", "08_04", "08_05",
            "09_01", "09_02", "10_01", "10_02", "10_03", "10_04", "10_05",
        ];
        string[] hyperspace =
        [
            "01_01", "02_00", "02_01", "03_01", "03_01_2", "03_02", "04_01",
            "04_02", "05_01", "05_02", "06_01", "07_01", "07_02", "07_03",
        ];
        var result = new Dictionary<string, (ZaMissionDescriptor, ulong, string)>(StringComparer.Ordinal);
        foreach (var mission in ZaMissionCatalog.MainMissions)
            Add(mission, "main", $"SYS_WORK_MAINQUEST_{main[mission.Number - 1]}");
        foreach (var mission in ZaMissionCatalog.HyperspaceMissions)
            Add(mission, "hyperspace", $"SYS_WORK_DLCQUEST_{hyperspace[mission.Number - 1]}");
        foreach (var mission in ZaMissionCatalog.AllSideMissions)
            Add(mission, mission.Kind == ZaMissionKind.ExtraSide ? "extra" : "side",
                $"SYS_WORK_QUEST_{mission.InternalSideId!.Value}");
        return result;

        void Add(ZaMissionDescriptor mission, string kind, string work) =>
            result.Add($"{kind}:{mission.Number}", (mission, ZaTrinityPathHasher.HashPath(work), work));
    }
}
