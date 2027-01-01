# Changelog

What changed in RpgPug, newest first. Every change gets a line here when it is committed. The
runtimes keep their own changelogs: [VxAce3DS](VxAce3DS/CHANGELOG.md) and
[RpgMV3DS](RpgMV3DS/CHANGELOG.md).

## Unreleased

- New submodule `PugRpgRuntime`: the code VxAce3DS and RpgMV3DS share, so a feature is written once. Both engines now build
  their start-up, log, bottom screen, save folder, memory allocators and test tools from it. `package-test.sh` no longer compares copies.

## Stable v5 (2026-12-31)

- Ships VxAce3DS stable v4 (unchanged) and RpgMV3DS `stable-mv-v3` (run in Azahar only, not on hardware yet).

- A checkbox on the Saves tab puts the PC saves inside the CIA (VX Ace and MV, off for every game you open). Also
  `--include-saves` for the command line and `package-test.sh`.
- MV games' PC saves are found too, and "Copy PC saves" puts them where RpgMV3DS looks.
- PC saves in a subfolder (Princess & Conquest's `Saves\`, LonaRPG's `UserData\`) are left out of the CIA too, and
  "Copy PC saves" now finds them and keeps their folder on the SD card.
- The window knows MV games: the speed check no longer says they can't be converted, and Tools shows the RpgMV3DS
  runtime and lets you pick another one.
- The download includes the MV runtime and its licences. `publish.ps1` no longer deletes the CIAs in `dist\RpgPug\outputs`.
- README: MV is experimental instead of not convertible.

## Stable v4 (2026-12-31)

- Ships VxAce3DS stable v4 (`vxace3ds_pnc_exit-check_2`). Hardware (2026-12-31): Princess & Conquest's map zoom works,
  and the game closed from the HOME Menu without a crash. RpgMV3DS moves to master with it (Fear & Hunger works on
  hardware, slow, no sound yet).
- VxAce3DS updated: an optional map zoom (a slider in the Screen panel), and faster scripts: Princess & Conquest's tavern
  runs at about 15.5 FPS in Azahar instead of 12. Test CIA `vxace3ds_pnc_zoom-speed_1`; checked in Azahar, not tested on
  hardware yet. The previous test on hardware (2026-12-19): the world map and the pug work, but Princess & Conquest crashes
  when it's closed from the HOME Menu.
- Both runtimes updated: an ASCII pug on the top screen while a game loads; Princess & Conquest's world map has its ground
  and opens more than twice as fast. Test CIAs `vxace3ds_pnc_worldmap_1`, `vxace3ds_lona_pug_1` and
  `rpgmv3ds_fearhunger_pug_1`; checked in Azahar, not tested on hardware yet.
- Stable checkpoint `stable-mv-v2`: the first RpgMV3DS build that works on a New 3DS XL (Fear & Hunger, slow, no sound
  yet). Hardware results of all three games are in the runtimes' TEST_RESULTS.md.
- Test CIAs are named `<project>_<game>_<testname>_<revision>` (e.g. `vxace3ds_pnc_bluetitle_1`). `package-test.sh`
  checks the name, finds the game by it, never uses a name twice, and keeps only each game's latest test in
  `test-cias\`. It also refuses to package when the two runtimes' bottom-screen code differs.
- RpgMV3DS updated: Fear & Hunger gets past the intro on the memory layout of a real 3DS (the "Loading Error" on
  hardware), and has the same bottom screen as VxAce3DS. Test CIA `rpgmv3ds_fearhunger_memory_1`; works on
  hardware (no sound yet). The first hardware tests (`mv-fix5-fh`, `v4-fix7-pnc`, `v4-fix8-sharp-lona`) are written up in the
  runtimes' TEST_RESULTS.md.
- VxAce3DS updated: LonaRPG's 2-3 s freezes in fights, Princess & Conquest's blue area, big memory blocks on a real 3DS,
  and the bottom screen shared with RpgMV3DS. Test CIAs `vxace3ds_lona_combat_2` and `vxace3ds_pnc_bluetitle_3`; checked
  in Azahar, not tested on hardware yet.
- A git-ignored `logs\` folder: `hardware\` for logs copied off the console, `build\` for build output.
- Test CIA `test-cias\mv-fix4-fh.cia` (RpgMV3DS 2a1a10d): Fear & Hunger with the property cache and the
  catch-up limit; loads and walks on the first real map in Azahar. Ready for a hardware test.
- RpgMV3DS updated: QuickJS property cache, and a catch-up limit (a slow frame runs fewer catch-up
  updates, so the game slows down instead of drawing rarely). Fear & Hunger's first real map 0.2 -> 2.2
  fps in Azahar, at about 4% of real-time speed (not tried on hardware yet; no sound yet).
- RpgMV3DS updated, **stable checkpoint `stable-mv-v1`** (mv-fix3-fh): from its CIA in Azahar, Fear & Hunger
  loads a save and the player walks on the first real map (0.2 fps there; not tried on hardware yet;
  no sound yet). Copies in `stable-builds\stable-mv-v1-fix3-fh.cia/.elf`. (The "first map" of the
  entry below was the intro's cutscene map.)
- RpgMV3DS updated: Fear & Hunger starts a new game and reaches its first map in Azahar (2.5 fps;
  run from the SD card, not tried on hardware yet; no sound yet).
- RpgMV3DS updated: Fear & Hunger reaches its title screen and main menu from its CIA in Azahar
  (mv-fix2-fh; not tried on hardware yet; no sound yet).
- RPG Maker MV games can be packaged (experimental, mv-quickjs branch): the www folder goes to
  romfs:/www/ for the new RpgMV3DS runtime (tools/rpgmv3ds.elf, or --mv-elf). PC saves in www/save and
  macOS __MACOSX folders are left out. package-test.sh picks the runtime from the game folder.
- Changelogs in every project.
- Screen button for the VX Ace top screen: fit, widen or stretch (not tested on hardware yet).
- BLACK SOULS I and II package and run alongside LonaRPG.
- Moving HOME Menu banners: the picture on a 3D card that sways or spins.
- Redesigned window: compact, with a HOME Menu preview.
- VX Ace games that keep their files in Game.rgss3a are unpacked at build time.

## Stable v3 (2026-12-14)

- Ships VxAce3DS v3-fix4 (JIT; close to native speed in LonaRPG's tutorial).

## Stable v2 (2026-12-13)

- Ships VxAce3DS fix7 (smooth on hardware, 17-24 FPS walking).

## Earlier

- 2026-12-12: renamed RpgCiaBuilder to RpgPug; VxAce3DS became a submodule; published packages check
  every dependency and ship licence texts.
- 2026-12-08: every CIA is stamped with a build label; package-test.sh added.
- 2026-12-08: first version: the packager (command line, WPF app, core).
