# Runtime Control

The next desktop edition is [Runtime Control Savestate](savestate/README.md).

A Windows launcher and local GTA VI story save editor for LarpCity. Edit the fields present in an installed slot and review the changes before applying them. Editing a LARP slot automatically backs up the profile. Decrypted JSAV files export as separate copies.

## Use

1. Run **LARP-Control-Setup-x64.exe** and open LARP Control from Start.
2. During setup, choose whether to use an existing LarpCity folder or download the official stable runtime for your GPU. You can also open **Settings → Set up LarpCity** later. For a fresh runtime, select your game folder in **Play**. Select a LarpCity installation and open **Save Editor**. For an Xbox-format LARP slot, use **Set up Xbox format** once. The app can fetch a pinned format reference or use a local Save Garage key file. It reads the reference as text and saves it locally.
3. Choose a story slot. Edit balances, health, armour, character attributes, or available completion parts. Add a saved outfit when the character has space. **Preview edits** shows the values that would change. Cheat flags are experimental.
4. Close the game before applying changes to a slot. Use **Backups** to restore the prior profile.

**Play & settings** retains the bundled Series S/X launchers. **LARP updates** installs checksum-verified releases next to the existing build and copies the profile, settings, and cache. **Diagnostics** gives access to the latest log, configuration files, and local log bundles.

Xbox and other XInput controllers can navigate the launcher. Use the D-pad or left stick to move, A to select, B to go back, LB/RB to switch pages, and Menu to open Play. Use the keyboard for typing and Windows file pickers. The **8 GB GPU preset** fills in 30 FPS and a 2500 MB stream budget, which you can review and apply in Play.

## Vodka

The **Vodka** page downloads and verifies stable Windows packages directly from [skuza-oss/vodka](https://github.com/skuza-oss/vodka) and runs the upstream command-line runtime. Game files are supplied separately. The game folder, selected version, and launch options are stored locally. Data, cache, and mods use separate Vodka folders that carry forward between versions. A manual selection of an older installed version pauses automatic switching.

Enable automatic updates to check on startup and hourly while the launcher is running. The launcher retains earlier runtime folders. Use the current upstream release notes for graphics, optional runtime libraries, and hardware requirements. If needed, optional runtime libraries can be placed under Vodka's shared dlss, fsr, or xess folders. In-game settings are available under F10. The Save Editor and Mod Store pages continue to target LarpCity installations.

## Build from source

On Windows x64 with Git, Python 3.13, Inno Setup 6 and .NET Framework 4.8 installed, run `powershell -NoProfile -File .\build.ps1 -InstallerCompiler <path-to-ISCC.exe>`.

The build pins the Save Lab and Save Garage commits and packages a Python runtime with binary dependencies. The editor processes save data locally. GitHub is contacted for LARP update checks and when fetching the optional Xbox format reference. The distribution does not include game files, save files, or the Xbox format reference.

## Credits and license

- The save editing and preview logic uses [GTA VI Save Lab by htsecurity](https://github.com/htsecurity/GTA-VI-Save-Lab), pinned at `a9d7d5ad35401927ce447ed1e5918c2d481f038a`.
- Based on Save Garage by NotHGM (https://github.com/NotHGM/save-garage). The Xbox format adapter uses its `v1.54.0` engine modules. This modified integration is unofficial and is not made, checked, or supported by NotHGM. The full notices and credits ship alongside the engine.
- LARP Control is distributed under [GPL-3.0](LICENSE). Rockstar Games and the LarpCity project do not endorse this launcher.

The original SaveSwap binary remains available through the repository history.

The [Runtime Control Mod Menu](https://github.com/the-decrypter/runtime-control-mod-menu) is available separately.
