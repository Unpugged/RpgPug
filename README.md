# RpgPug: RPG Maker → 3DS CIA builder

Turns an RPG Maker game folder into an installable 3DS `.cia`, in the style of New Super Ultimate Injector:
pick a game and everything is auto-detected (engine, title, icon, banner). Change anything you like, then click **Build CIA**.

| Engine | Status |
|---|---|
| RPG Maker 2000 / 2003 | ✅ Packaged with **EasyRPG Player** for 3DS |
| VX Ace | ✅ Packaged with the **VxAce3DS** runtime |
| XP / VX | ❌ Detected, not convertible yet |
| MV | 🧪 Experimental: packaged with the **RpgMV3DS** runtime. New 3DS only, very slow, no sound yet |
| MZ | ❌ Detected, not convertible yet |

## Playing a built CIA on your 3DS

You need a 3DS with custom firmware (any model; see [3ds.hacks.guide](https://3ds.hacks.guide) if yours isn't
set up yet).

1. Built CIAs land in the `outputs` folder next to the program (change it in the app; you can point it straight at
   your SD card). Copy the `.cia` to your SD card, for example into `sd:/cias/`.
2. On the 3DS, open **FBI**, go to *SD → cias*, select the file and choose *Install CIA*.
3. The game now has its own icon on the Home Menu.
4. **One-time step for sound:** make sure `sd:/3ds/dspfirm.cdc` exists (see below). Without it the game runs, but silently.

### Sound on a real 3DS: `dspfirm.cdc`

The 3DS plays sound through a separate audio chip (the DSP). The chip needs firmware that Nintendo ships inside the
system, and homebrew isn't allowed to include it. Every homebrew app, these games included, loads it from
`sd:/3ds/dspfirm.cdc`, so you only dump it once from your own console:

1. Put the SD card in your PC and look for `3ds/dspfirm.cdc`. If it's already there (many setup guides create it),
   you're done.
2. Otherwise download the latest **DSP1** release by zoogie from <https://github.com/zoogie/DSP1/releases>.
   - `DSP1.cia`: copy it to the SD card and install it with FBI, like the game.
   - or `DSP1.3dsx`: copy it to `sd:/3ds/` and start it from the Homebrew Launcher.
3. Run DSP1 once. It writes `sd:/3ds/dspfirm.cdc`, then you can exit it.
4. You can uninstall DSP1 afterwards (FBI → *Titles*); the file stays.

Emulators such as Azahar/Citra don't need this file.

If a game is still silent, check `log.txt` in the game's folder under `sd:/rpgcia/logs/` (VX Ace games; games built
before 2026-12-17 write `sd:/rpgcia/vxace3ds/log.txt`). It says `Audio off: ndspInit failed` when the
firmware is missing.

### Movies (VX Ace)

The 3DS can't decode the Theora `.ogv` movies VX Ace uses, so the builder converts `Movies/*` to a 3DS-friendly
format (at most 400×240, 30 fps) while building, using the `ffmpeg.exe` and `ffprobe.exe` that ship in `tools/`.
If they're removed, the build still works and the game skips its movies.

## Getting the source

The VX Ace runtime, [VxAce3DS](https://github.com/Unpugged/VxAce3DS), and the MV runtime,
[RpgMV3DS](https://github.com/Unpugged/RpgMV3DS), and the
code they are going to share, [PugRpgRuntime](https://github.com/Unpugged/PugRpgRuntime), are submodules, so one command gets everything:

```
git clone --recurse-submodules https://github.com/Unpugged/RpgPug
```

Already cloned without it? Run `git submodule update --init --recursive`.

The programs in `tools/` are not in the repository. To build CIAs from a source checkout, put `makerom.exe`,
`bannertool.exe`, `ffmpeg.exe`, `ffprobe.exe` and the runtime ELFs there yourself ([tools/README.md](tools/README.md) says where to get each one).
The packaged download already includes them all.

## Projects

```
VxAce3DS/              the VX Ace runtime and its analyzer (submodule; has its own README)
RpgMV3DS/              the MV runtime (submodule; has its own README)
PugRpgRuntime/         what both runtimes will share (submodule; only the plan so far)
src/
  RpgPug.Core   detection, icon/banner extraction + rendering, build pipeline (shared)
  RpgPug.App    WPF GUI, MVVM (Views → ViewModels → Core; dialogs behind IDialogService)
  RpgPug.Cli    console app "rpgcia": same pipeline, everything auto-detected
tools/                 everything the build needs (included in the packaged download only): makerom, bannertool,
                       easyrpg-player.elf, vxace3ds.elf, rpgmv3ds.elf, ffmpeg/ffprobe (see tools/README.md)
licenses/              licence texts for everything bundled in the download
outputs/               built CIAs go here by default (change it in the app, e.g. to your SD card)
```

Build: `dotnet build` (.NET 9 SDK, Windows).
Package the download: `powershell -ExecutionPolicy Bypass -File publish.ps1`. It writes `dist/RpgPug-win-x64.zip` with the app,
the CLI, .NET itself, everything in `tools/` and the licence texts, so it runs on a PC with nothing installed.
Run the GUI: `src\RpgPug.App\bin\Debug\net9.0-windows\RpgPug.exe`. You can drop a game folder on the window.

## What gets auto-detected

- **Engine:** by the files each RPG Maker always ships (`RPG_RT.ldb`/`.lmt`, `Game.rgss3a`, `www/data/System.json`, …).
  If you pick a folder that only wraps the game folder, the one below it is found.
- **Title:** `RPG_RT.ini` `GameTitle` (2000/2003), `Game.ini` (XP/VX/Ace), `System.json` (MV/MZ), else the folder name.
- **Icon:** the largest icon in `RPG_RT.exe`/`Game.exe` (or MV/MZ `icon/icon.png`), scaled to 48×48.
- **Banner:** the title screen from `Title/` (including 2000's `.xyz` format), scaled to 256×128.
- **Unique ID:** a hash of the title, so rebuilding the same game updates the installed copy instead of adding a second one.
- **Warnings:** RTP dependence, DynRPG plugins, patched runtimes.

Pixel-art scaling upscales small images by a whole-number factor first, so a 32×32 exe icon stays crisp at 48×48.

## 3DS models

One CIA runs on every model. 3DS and 3DS XL (and 2DS) are the same hardware; the XL just has bigger screens.
The real split is **original vs New 3DS**, and the CIA covers both. Original models read `SystemMode`, New models read
`SystemModeExt`, and the 804 MHz and L2 cache boost in the RSF only applies on New models.

The **Target** preset picks the memory sizes: *All models* (64/124MB, the default; 124MB is the most a retail New 3DS gives),
*Big game: original 3DS boost* (96MB; the Home button may not work), or *Custom*. CLI: `--target all|old-boost`.

When a game is loaded, a heuristic check flags things that may struggle on **original** models: MP3/OGG music
(costly to decode at 268 MHz), large picture sets (decoded size compared with the 64MB budget) and very large games.

## Saves

The CIA's built-in files are read-only, so runtimes keep saves on the SD card. To keep every converted game's saves in one
place whatever engine it uses, each CIA carries a small manifest, `romfs:/rpgcia.ini`:

```ini
[RpgCia]
Version=1
TitleId=000400000EC3EA00
SavePath=sdmc:/rpgcia/saves/000400000EC3EA00
```

All bundled runtimes (EasyRPG Player, VxAce3DS and RpgMV3DS) save to `SavePath`, and the builder shows that folder before you
build. If you set your own runtime ELF under **Tools** and it doesn't read the manifest, the builder warns you.

- **PC saves (`Save##.lsd`, `Save##.rvdata2`, `file#.rpgsave`, in the game folder or a folder in it)** are left out of the CIA. With *Copy PC saves* on, they're copied to the right
  folder on your SD card (pick its drive), or into an `SD card` folder next to the CIA for you to copy over.
  Saves already on the card are never overwritten. EasyRPG uses RPG_RT's save format, so PC saves load as they are.
- **The save folder follows the unique ID** (title ID = `00040000` + unique ID + `00`). Keep the ID the same
  when rebuilding a game, or its saves seem to vanish.
- **Put the PC saves inside the CIA** (Saves tab, off for every game you open; VX Ace and MV) packs them along, so the game has
  them without touching the SD card. A save made on the 3DS is used instead of the packed one. Don't share such a CIA.
- CLI: `--save-root`, `--sd <drive>`, `--no-saves`, `--include-saves`, `--copy-saves` (copy only, no build).

## Build pipeline

1. Render `icon.png` and `banner.png`, and write `banner.wav` (your WAV, or 1 s of silence).
2. `bannertool makesmdh` → `icon.icn`, then `bannertool makebanner` → `banner.bnr`. A moving banner (Sway / Spin) is first
   built as `banner.cgfx` from a template ([tools/banner](tools/banner/README.md)) and passed with `-ci`.
3. Copy the game into `romfs/`, leaving out `.exe`/`.dll` and optionally merging an RTP. The game's own files win.
4. `makerom -f cia` with the runtime ELF for the engine (EasyRPG, VxAce3DS or RpgMV3DS), `template.rsf`, icon, banner and RomFS.
   EasyRPG's 3DS build starts a game automatically when `romfs:/RPG_RT.lmt` exists,
   so the game goes at the RomFS root (confirmed in EasyRPG's `src/platform/3ds/main.cpp`).
5. After a successful build, copy the PC saves if that option is on.

Everything runs in a temp work folder. If a build fails, the folder is kept and the log shows its path.

## CLI

```
rpgcia "C:\Games\My Game"                       build "<title>.cia" next to the game folder
rpgcia "C:\Games\My Game" --detect              show what was detected
rpgcia "C:\Games\My Game" --export-assets out   write the rendered icon.png / banner.png
rpgcia "C:\Games\My Game" --rtp "C:\RTP\2003" --title "My Game" --audio jingle.wav -o mygame.cia
```

Run `rpgcia --help` for every option.

## Still to verify on a real 3DS or emulator

VX Ace: LonaRPG is playable on a real New 3DS XL, close to full speed outside crowded areas. Other VX Ace games are next.
Still worth checking:

- **`template.rsf`:** this is the standard homebrew template. It can be overridden by dropping a `template.rsf` in `tools/`.
- **Non-ASCII titles:** some bannertool builds mangle non-ASCII titles (the log warns when a title has them).
