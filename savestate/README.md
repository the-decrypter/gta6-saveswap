# Runtime Control Savestate

Savestate is the next desktop edition of Runtime Control. The same interface runs on Windows x64, Apple silicon macOS, and x86-64 Linux. The 4.0.0 beta is in development. Production installers and automatic updates depend on the signed release job.

## Back up a game

1. Create a profile and choose its save file or a folder dedicated to saves. You can add several profiles, including different runtimes.
2. Enable scheduled snapshots and choose the interval and how many scheduled copies to keep. Savestate runs this schedule while the app is open and the computer is awake. Save in the game so the runtime writes to disk.
3. Select **Snapshot now** for a manual copy. Use **Save library** to search snapshots and export verified copies. Automatic retention applies to scheduled snapshots only. Exports go into new folders and keep the original filenames.
4. Optionally set an export folder for each profile, including a mounted USB drive or a synced folder you manage. Use **Xbox handoff** or **PS5 handoff** for platform help. Savestate can import existing local console exports. It cannot sign into your console, write its cloud saves, or convert an arbitrary runtime save into an installable console save.

Snapshots cover files on disk, including unknown formats. Editing support depends on the format and the fields present in each save. Xbox-format editing may need a format file you already have. The bundled editor uses Save Lab and Save Garage's local format and editing modules. Given a compatible archive, the editor can select a slot and export decrypted JSAV. A LarpCity slot exports as a separate folder in its original runtime format. The editor previews changes and never writes over the source.

## Upgrade and migrate

Savestate's updater uses a stable app identifier so subsequent installers replace the managed installation. Settings, save snapshots and exports live outside the application directory. The Windows installer also detects the old per-user Inno Setup edition in its default directory and runs its registered uninstaller. Custom installations, portable copies and installations belonging to other accounts require manual removal. The old launcher and its releases remain in repository history.

On Windows, Savestate imports existing LarpCity save paths from the old app's preferences when those folders are present. Imported profiles start with scheduling off. Old backups stay in their existing runtime folders. Use **Import folder** to copy older backups into the Savestate library.

## Build and release

Use Node 24, Git, and Python 3.13 on the target platform. In this folder, run:

```sh
npm ci
npm test
python -m pip install pyinstaller==6.21.0 cryptography==46.0.7
python scripts/build_engine.py
node scripts/check_engine.cjs
npm start
npm run package
```

The Savestate workflow builds packages per operating system. On a tag matching the package version, it requires Windows signing and macOS signing and notarization secrets, then creates a GitHub draft release with the update metadata. Review the build and publish the draft to make it available. The beta updater uses GitHub prereleases. Linux updates use the packaged AppImage. Release notes open on the first launch after a version change unless disabled in Settings.

## Credits

Distributed under [GPL-3.0](../LICENSE). The local editor bundles [GTA VI Save Lab](https://github.com/htsecurity/GTA-VI-Save-Lab) at a9d7d5ad35401927ce447ed1e5918c2d481f038a and uses [Save Garage](https://github.com/NotHGM/save-garage) v1.54.0 for local formats and garage editing. Upstream notices travel with the engine. This integration is unofficial.
