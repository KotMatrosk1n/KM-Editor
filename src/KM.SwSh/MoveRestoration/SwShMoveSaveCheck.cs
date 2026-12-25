// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Projects;
using PKHeX.Core;

namespace KM.SwSh.MoveRestoration;

internal sealed record SwShMoveSaveCheck(string Status, Dictionary<int, int> Counts)
{
    internal static SwShMoveSaveCheck Read(ProjectPaths paths)
    {
        if (string.IsNullOrWhiteSpace(paths.SaveFilePath)) return new("missing", []);
        try
        {
            using var input = File.OpenRead(paths.SaveFilePath);
            if (input.Length is <= 0 or > 64 * 1024 * 1024) return new("invalid", []);
            var bytes = new byte[input.Length];
            input.ReadExactly(bytes);
            if (SaveUtil.GetSaveFile(bytes, paths.SaveFilePath) is not SAV8SWSH save || !save.ChecksumsValid
                || save.Version != (paths.SelectedGame == ProjectGame.Sword ? GameVersion.SW : GameVersion.SH))
                return new("invalid", []);

            var counts = new Dictionary<int, int>();
            foreach (var pokemon in save.PartyData.Concat(save.BoxData)) Count(pokemon);
            for (var slot = 0; slot < 2; slot++)
            {
                if (save.Daycare.GetDaycare1SlotOccupied(slot)) CountNursery(slot);
                if (save.Daycare.GetDaycare2SlotOccupied(slot)) CountNursery(slot + 2);
            }
            return new("checked", counts);

            void CountNursery(int slot) => Count(new PK8(save.Daycare[slot][..328].ToArray()));

            void Count(PKM pokemon)
            {
                if (pokemon.Species == 0) return;
                if (!pokemon.ChecksumValid) throw new InvalidDataException();
                var ids = new HashSet<ushort>(pokemon.Moves)
                {
                    pokemon.RelearnMove1, pokemon.RelearnMove2, pokemon.RelearnMove3, pokemon.RelearnMove4
                };
                foreach (var id in ids)
                    if (id != 0) counts[id] = counts.GetValueOrDefault(id) + 1;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException or IndexOutOfRangeException)
        {
            return new("invalid", []);
        }
    }
}
