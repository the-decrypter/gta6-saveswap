# Vendored Save Garage engine

Based on Save Garage by NotHGM (https://github.com/NotHGM/save-garage)

- Upstream: https://github.com/NotHGM/save-garage
- Tag: `v1.54.0`
- Commit: `d4b6a4a9bf95450121252d25412ba4b655c681c4`
- Released: 2026-12-07 (`date-released` in the tag's CITATION.cff)
- Copied: 2026-12-07, from a verified source tarball of that tag
- Licence: GNU GPL v3 with the additional terms (section 7) in [NOTICE](NOTICE); see [LICENSE](LICENSE) and
  [CREDITS.md](CREDITS.md). Save Garage includes work by CoreyLyu76 (gta6-save-editor, the money editor in
  `engine/money.py`), EizoVoid (GTA-VI-61-CheatCodes-Unlocker, the cheat mapping in `engine/cheatdata.py`), the
  NeonTideVI project Neon Tide (GPL-3.0-or-later, in `engine/garage.py`, `engine/garagestock.py` and
  `engine/garagepolice.py`), SaveRift contributors (the Apache-2.0 native vehicle catalog in `engine/garagestock.py`),
  NotHGM's gta6-hash-database (MIT, the garment names in `engine/garmentdata.py` and `engine/outfitdata.py`), DKSus17
  and the XenoKing car library (the Standout vehicles in `engine/standoutdata.py`), GTA VI Explorer by Mic Scripts (the
  data behind `engine/outfitdata.py`, `engine/storyhair.py`, `engine/items.py` and `engine/tryonpieces.py`) and
  AlexZero (the saved outfits and catalogue garments captured with the Leonida mod menu). See CREDITS.md for the full
  list.

GTA VI Save Lab is a modified version of Save Garage, not the official one, and is not made, checked, supported or
endorsed by NotHGM.

## What was copied

A subset of upstream: `NOTICE`, `LICENSE` and `CREDITS.md` from the repository root (`LICENSE` is byte-identical to
the one vendored before), and the 88 engine modules below.

How the module list was found: `scripts/lock_engine.py` starts from `engine_loader.MAIN_MODULES` and follows every
`import` and `from ... import` at any depth, function-local imports included, keeping each name that exists as a
module in upstream `engine/`. The modules below are exactly that closure; every one was copied byte for byte, and no
module outside it was copied. Adding `outfits` to `MAIN_MODULES` does not change the closure (`savedit` already
imports it); it only makes the module available to the editor. Outside the closure the modules import only the Python
standard library, and none of them imports a network, process or native-code module (checked by
`tests/test_engine_vendor.py`).

### Files the engine names but Save Lab does not ship

- `engine/teleport.py` names `ui/map/ground.bin.gz` (the Teleport map's ground grid) and reads it only when a
  `teleport` edit is applied.
- `engine/standout.py` names `ui/art/standouts` (photos of the Standout vehicles) and reads it only from the Garage's
  Standout vehicles.

Save Lab never sends a `teleport`, `garage` or `guns` edit and never calls those readers, so neither path is used. The
files are not vendored: `ui/art` is pictures of Rockstar's game, not GPL code, and the map grid is only needed by the
Teleport map.

## Tested completion parts

Save Lab labels four Completion parts Tested: gyms, discoveries, meditation and fencing. The v1.54.0 README's
Completion status says "gym memberships and map discoveries confirmed in game too". Meditation and fencing were
confirmed in game in the v1.36.2 notes and are not named again. Before the bump, each of the four parts was applied
with both engines to temporary copies of 13 real saves (52 runs): the v1.54.0 output has the same section bytes as
v1.36.2 on every save. The only difference is the trailing zero padding of the file (`money.jsav_padding`), which
upstream changed on purpose because the old padding made some slots unreadable on a PS5. So all four keep their label.
No save data is kept here or in the repository.

## Modifications

No files modified. Every file here is byte-for-byte identical to the tag above. `engine-sha256.json` at the repository
root records the SHA-256 of each module, and the editor refuses to run a module whose hash differs.

## Modules

- `engine/activities.py`
- `engine/activities2.py`
- `engine/ammo.py`
- `engine/challenges.py`
- `engine/cheatdata.py`
- `engine/checklist.py`
- `engine/collectibles2.py`
- `engine/compendium.py`
- `engine/completiondata.py`
- `engine/consumables.py`
- `engine/discovery.py`
- `engine/equip.py`
- `engine/featurelib.py`
- `engine/fencing.py`
- `engine/fog.py`
- `engine/fogdata.py`
- `engine/fogleave.py`
- `engine/gamekits.py`
- `engine/gamelabels.py`
- `engine/gamenames.py`
- `engine/gamewardrobeitems.py`
- `engine/gangs.py`
- `engine/garage.py`
- `engine/garagearmed.py`
- `engine/garagedata.py`
- `engine/garagelooks.py`
- `engine/garagemods.py`
- `engine/garageplates.py`
- `engine/garagepolice.py`
- `engine/garagepolicekit.py`
- `engine/garagepolicevariants.py`
- `engine/garagestock.py`
- `engine/garagetracker.py`
- `engine/garagevariants.py`
- `engine/garmentdata.py`
- `engine/garmentdrops.py`
- `engine/garmentfamilies.py`
- `engine/garmentnames.py`
- `engine/growth.py`
- `engine/gundata.py`
- `engine/guns.py`
- `engine/gunvariants.py`
- `engine/gyms.py`
- `engine/hairdata.py`
- `engine/hashnames.py`
- `engine/hideoutwatches.py`
- `engine/hoops.py`
- `engine/invrepair.py`
- `engine/itemcatalog.py`
- `engine/itemnames.py`
- `engine/items.py`
- `engine/jsonedit.py`
- `engine/levels.py`
- `engine/lookrepair.py`
- `engine/meanings.py`
- `engine/money.py`
- `engine/npcgarments.py`
- `engine/outfitdata.py`
- `engine/outfiteditor.py`
- `engine/outfits.py`
- `engine/player.py`
- `engine/removeclothes.py`
- `engine/robberies.py`
- `engine/savebrowse.py`
- `engine/savedit.py`
- `engine/savekeys.py`
- `engine/sidemissions.py`
- `engine/sidemissionsdata.py`
- `engine/socialposts.py`
- `engine/standout.py`
- `engine/standoutdata.py`
- `engine/statnames.py`
- `engine/storyfixes.py`
- `engine/storyhair.py`
- `engine/tasks.py`
- `engine/tattoos.py`
- `engine/teleport.py`
- `engine/teleportdata.py`
- `engine/textlabels.py`
- `engine/tryonpieces.py`
- `engine/vehiclenames.py`
- `engine/vehicles_compendium.py`
- `engine/vehicleshare.py`
- `engine/vehicleshare_data.py`
- `engine/weaponawards.py`
- `engine/weaponunlocks.py`
- `engine/wearstates.py`
- `engine/world.py`

## Updating

Copy the new tag's reachable modules over `engine/` (and delete any that are no longer reachable), run
`python3 scripts/lock_engine.py vendor/save-garage/engine`, update this file and `ENGINE_VERSION` in
`engine_loader.py`, and run the tests.
