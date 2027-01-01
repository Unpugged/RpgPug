# tools/

In the packaged download, everything the builder needs ships in this folder, ready to use.

In a source checkout only this file and the patch are here: the programs below are not committed, so add them yourself
(see "Where to get them"). `publish.ps1` then packages them all into the download, and stops if one is missing.

| File | What it is |
|---|---|
| `makerom.exe` | Builds the CIA (Project_CTR) |
| `bannertool.exe` | Builds the SMDH icon and the Home Menu banner |
| `easyrpg-player.elf` | EasyRPG Player for 3DS, the runtime for RPG Maker 2000/2003 games. Built with RpgPug's save-folder support included |
| `vxace3ds.elf` | VxAce3DS, the runtime for RPG Maker VX Ace games |
| `rpgmv3ds.elf` | RpgMV3DS, the runtime for RPG Maker MV games (experimental) |
| `ffmpeg.exe`, `ffprobe.exe`, `ffmpeg-LICENSE.txt` | Convert VX Ace movies to a format the 3DS can play |
| `template.rsf` *(optional, not included)* | Drop one here to replace the built-in RSF, only if you need different permissions or memory settings |

The builder finds this folder next to the program (or in any parent folder). You can point it somewhere else with the
`RPGCIA_TOOLS` environment variable, override a single file in the GUI under **Tools**, or pass `--makerom`,
`--bannertool`, `--elf`, `--vxace-elf`, `--mv-elf` or `--ffmpeg` to the CLI. Leave a path empty to use the file from this folder.

## Where to get them

| File | Version we ship | Source |
|---|---|---|
| `makerom.exe` | 0.19.0 | <https://github.com/3DSGuy/Project_CTR/releases> |
| `bannertool.exe` | 1.2.0 | <https://github.com/carstene1ns/3ds-bannertool/releases> (offers 1.2.2 and later, which we have not tested) |
| `ffmpeg.exe`, `ffprobe.exe` | 8.0.1 essentials | <https://www.gyan.dev/ffmpeg/builds/>; save its `LICENSE` as `ffmpeg-LICENSE.txt` |
| `easyrpg-player.elf` | see "Licences and source" | Build EasyRPG Player for 3DS with the patch applied |
| `vxace3ds.elf` | this repository's submodule | Build it in `VxAce3DS/runtime` (see its README) and copy it here |
| `rpgmv3ds.elf` | this repository's submodule | Build it in `RpgMV3DS/runtime` (see its README) and copy it here |

## Saves

All runtimes save where the CIA's `romfs:/rpgcia.ini` says (default `sdmc:/rpgcia/saves/<title id>`), so every
converted game keeps its saves in one place.

## Licences and source

The licence texts are in the `licenses` folder next to this one.

EasyRPG Player is GPLv3. `easyrpg-player.elf` is built from
[EasyRPG Player `f7dc476`](https://github.com/EasyRPG/Player/tree/f7dc476f919752f01b6e80424e09d012e8ea844b) and
[liblcf `6854310`](https://github.com/EasyRPG/liblcf/tree/6854310c3432e553fd4ae672ce861899c80c3bd0) with one change,
`easyrpg-rpgcia-savepath.patch` (it reads the save folder from `romfs:/rpgcia.ini`). The patch is included as part of
the source for that build; you don't need to apply it. If you share CIAs that contain EasyRPG, the GPL applies to them,
including offering the source: EasyRPG Player (<https://github.com/EasyRPG/Player>) plus this patch.

`ffmpeg.exe` and `ffprobe.exe` are the GPLv3 static build 8.0.1 from <https://www.gyan.dev/ffmpeg/builds/> (licence in
`ffmpeg-LICENSE.txt`; source at <https://ffmpeg.org>). makerom and bannertool are under their own open-source licences.
