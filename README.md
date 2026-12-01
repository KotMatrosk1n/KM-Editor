# KM Editor

[![Latest release](https://img.shields.io/github/v/release/KotMatrosk1n/KM-Editor?label=release)](https://github.com/KotMatrosk1n/KM-Editor/releases/latest)
[![License](https://img.shields.io/badge/license-GPL--3.0--only-lightgrey)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20x64-0078D6)
![Built with](https://img.shields.io/badge/built%20with-.NET%2011%20%2B%20Tauri%202-512BD4)
![Supported games](https://img.shields.io/badge/supports-SwSh%20%7C%20SV%20%7C%20Z--A%20%7C%20PLA-red)
![Localization](https://img.shields.io/badge/localized-EN%20%7C%20ES%20%7C%20FR%20%7C%20DE%20%7C%20RU%20%7C%20UKR%20%7C%20ZH-orange)

Build and combine pokemon mods on Windows. Change what pokemon learn, rebuild trainer teams, and choose what players find in the wild. KM Editor supports Sword and Shield, Scarlet and Violet, Legends Z-A, and Legends Arceus.

[Download for Windows](https://github.com/KotMatrosk1n/KM-Editor/releases/latest) | [User guide](https://github.com/KotMatrosk1n/KM-Editor/wiki) | [Supported games](#supported-games) | [Report an issue](https://github.com/KotMatrosk1n/KM-Editor/issues/new/choose)

![The Sword Trainers editor showing Nessa’s party, Drednaw’s level 28 draft, its held item and moves, and its projected stats](docs/assets/km-editor-trainers.webp)

*In this Sword example, Nessa’s Drednaw is raised to level 28. The Party view shows its moves, held item, and projected stats as you edit.*

## Quick Start

1. Run the Windows x64 installer and select your game from the welcome hub.
2. In **Project Setup**, select clean **Base RomFS** and **Base ExeFS** folders from your own game dump and choose a separate **Output Root**.
3. Set a compression support folder if your game requires it, then select **Validate Paths**. See the requirements for each game in [Project Setup](https://github.com/KotMatrosk1n/KM-Editor/wiki/Project-Setup).
4. Select **Start Editing** in an editor and stage your edits. Open **Changes** to review and apply them to your Output Root.

Follow your first edit from staging to output in the [Editing Workflow guide](https://github.com/KotMatrosk1n/KM-Editor/wiki/Editing-Workflow). See [Output Safety and Recovery](https://github.com/KotMatrosk1n/KM-Editor/wiki/Output-Safety-And-Recovery) for History and checkpoints.

## Editors and Tools

Build a balance mod, a challenge run, or a new encounter lineup using the editors for your game. Change a species’ stats and evolutions, give a rival a new team, or set which items wild pokemon can carry.

Start a mod from a clean game dump or continue editing supported files in an existing Output Root. **Changes** shows what will be written, and your clean game files stay intact.

## Edit Wild Encounters

Choose a location, select an encounter slot, and change its species, level range, or relative weight. In Scarlet and Violet, you can also change the item a wild pokemon can hold and how often it appears with that item. [Wild Encounters guide](https://github.com/KotMatrosk1n/KM-Editor/wiki/Scarlet-and-Violet-Wild-Encounters-Editor)

![The Scarlet Wild Encounters editor showing the South Province (Area One) slot list, Fletchling’s 25 percent share, and a draft 30 percent Oran Berry chance](docs/assets/km-editor-wild-encounters.webp)

*In this Scarlet example, Fletchling has a 25% share of this grass encounter list and a 30% chance to hold an Oran Berry.*

## Rebalance Battles

Make Ice resist Water in the Type Chart, then adjust move power or accuracy to fit the new matchup. In Sword and Shield, save a Randomizer seed to replay a shuffle of encounters, trainer teams, and shop inventory. [Type Chart guide](https://github.com/KotMatrosk1n/KM-Editor/wiki/Type-Chart) · [Randomizer guide](https://github.com/KotMatrosk1n/KM-Editor/wiki/Randomizer)

## Supported Games

Each game has its own editors. The guides cover compatible versions, available edits, and output formats such as LayeredFS and Trinity Mod Manager where available.

| Game | Example edits |
| --- | --- |
| [Sword and Shield](https://github.com/KotMatrosk1n/KM-Editor/wiki/Sword-and-Shield-Overview) | Rebuild Gym teams, change raid rewards, or adjust which items shops sell. |
| [Scarlet and Violet](https://github.com/KotMatrosk1n/KM-Editor/wiki/Scarlet-and-Violet-Overview) | Change wild encounter slots and their held item chances in Paldea, Kitakami, and Blueberry Academy. |
| [Legends Z-A](https://github.com/KotMatrosk1n/KM-Editor/wiki/Legends-Z-A-Overview) | Set wild spawner weights, tune Alpha traits, or replace supported scripted boss moves. |
| [Legends Arceus](https://github.com/KotMatrosk1n/KM-Editor/wiki/Legends-Arceus-Overview) | Change Alpha traits, outbreak species, and space time distortion encounters. |

## Work with Models and Game Data

Preview models and play their animations before changing supported textures or materials. Sound Studio lets you browse and listen to supported game audio. [3D Model Editor guide](https://github.com/KotMatrosk1n/KM-Editor/wiki/3D-Model-Editor) · [Sound Studio guide](https://github.com/KotMatrosk1n/KM-Editor/wiki/Sound-Studio)

For edits across many records, export supported categories to YAML, edit the values, and stage them through Dump Importer. For example, adjust a group of trainer party levels in a text editor, then review those edits together in Changes. [Editable YAML guide](docs/game-dump-yaml.md)

## Combine Mods

Open Mod Merger to combine mod folders or ZIP, RAR, and 7z archives for Sword, Shield, Scarlet, Violet, and Legends Z-A. Basic mode compares the supplied mods and can run without a game dump.

Advanced mode uses matching original game files to combine independent edits to supported records. If one mod raises a species’ Attack and another changes its type, both edits can carry through. When two mods change the same field to different values, choose which one to keep during review. [Mod Merger guide](docs/mod-merger.md)

## Help and Community

For setup and troubleshooting, see [Installing and Updating](https://github.com/KotMatrosk1n/KM-Editor/wiki/Installing-and-Updating) and [Error Codes and Diagnostics](https://github.com/KotMatrosk1n/KM-Editor/wiki/Error-Codes-And-Diagnostics).

[Join KM Hub on Discord](https://discord.gg/ess4reb5eB)

Find KM Editor on GameBanana for [Sword and Shield](https://gamebanana.com/tools/23044), [Scarlet and Violet](https://gamebanana.com/tools/23103), and [Legends Z-A](https://gamebanana.com/tools/23168).

## Languages and Network Use

The interface is available in English, Spanish, French, German, Russian, Ukrainian, and Simplified Chinese.

Update checks use GitHub, and KM Editor may request missing sprite images from Pokémon Showdown. Project files stay on your computer.

## Contributing

See the [Contributing Guide](CONTRIBUTING.md) for development setup and project checks, the [Code of Conduct](CODE_OF_CONDUCT.md) for community standards, and the [Security Policy](SECURITY.md) for private reports.

## License and Asset Credits

KM Editor is an unofficial fan project. Its source code is distributed under the [GPL 3.0 only license](LICENSE). Names, trademarks, and artwork belong to their respective owners.

Third party assets retain their own terms. See the [Pokémon Showdown sprite credits](https://pokemonshowdown.com/credits) and the notices for [item icons](apps/desktop/public/item-icons/NOTICE.txt), [party sprites](src/KM.Tools/Resources/PartySprites/NOTICE.txt), [Starmobile artwork](apps/desktop/public/sprites/starmobiles/NOTICE.txt), and the [audio decoder](apps/desktop/public/audio-decoder/NOTICE.txt).
