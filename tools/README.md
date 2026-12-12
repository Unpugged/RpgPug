# tools/

In the packaged download, everything the builder needs ships in this folder, ready to use.

In a source checkout only this file and the patch are here: the programs below are not committed, so add them yourself.
`vxace3ds.elf` is built from the `VxAce3DS` submodule (see its `runtime/README.md`).

| File | What it is |
|---|---|
| `makerom.exe` | Builds the CIA (Project_CTR) |
| `bannertool.exe` | Builds the SMDH icon and the Home Menu banner |
| `easyrpg-player.elf` | EasyRPG Player for 3DS, the runtime for RPG Maker 2000/2003 games. Built with RpgPug's save-folder support included |
| `vxace3ds.elf` | VxAce3DS, the runtime for RPG Maker VX Ace games |
| `ffmpeg.exe`, `ffprobe.exe`, `ffmpeg-LICENSE.txt` | Convert VX Ace movies to a format the 3DS can play |
| `template.rsf` *(optional, not included)* | Drop one here to replace the built-in RSF, only if you need different permissions or memory settings |

The builder finds this folder next to the program (or in any parent folder). You can point it somewhere else with the
`RPGCIA_TOOLS` environment variable, override a single file in the GUI under **Tools**, or pass `--makerom`,
`--bannertool`, `--elf`, `--vxace-elf` or `--ffmpeg` to the CLI. Leave a path empty to use the file from this folder.

## Saves

Both runtimes save where the CIA's `romfs:/rpgcia.ini` says (default `sdmc:/rpgcia/saves/<title id>`), so every
converted game keeps its saves in one place.

## Licences and source

EasyRPG Player is GPLv3. `easyrpg-player.elf` is built from EasyRPG Player `master` with one change,
`easyrpg-rpgcia-savepath.patch` (it reads the save folder from `romfs:/rpgcia.ini`). The patch is included as part of
the source for that build; you don't need to apply it. If you share CIAs that contain EasyRPG, the GPL applies to them,
including offering the source: EasyRPG Player (<https://github.com/EasyRPG/Player>) plus this patch.

`ffmpeg.exe` and `ffprobe.exe` are the GPLv3 static build 8.0.1 from <https://www.gyan.dev/ffmpeg/builds/> (licence in
`ffmpeg-LICENSE.txt`; source at <https://ffmpeg.org>). makerom and bannertool are under their own open-source licences.
