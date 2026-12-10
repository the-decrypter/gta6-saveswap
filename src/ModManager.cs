using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SaveStudio
{
    internal enum ModInstallKind
    {
        BuiltInTrainer,
        LarpRootOverlay,
        ShviDualFolder,
        ShviPlugin,
        M0Manual,
        BinProxyDxgi,
        BinProxyWinmm,
        BinFolderExtract,
        ViceHookMods,
        ExternalTool,
        GameFolderTool
    }

    internal sealed class ModStoreItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Author { get; set; }
        public string Repo { get; set; }
        public string AssetPattern { get; set; }
        public ModInstallKind Kind { get; set; }
        public string ActivationKey { get; set; }
        public string ControllerKey { get; set; }
        public string ExtraKeys { get; set; }
        public string CompatibilityNote { get; set; }
        public string Description { get; set; }
        public string InstallSummary { get; set; }
        public bool Installed { get; set; }
        public bool Enabled { get; set; }
        public string InstalledTag { get; set; }

        public string RepoUrl
        {
            get { return "https://github.com/" + Repo; }
        }

        public string StatusBadge
        {
            get
            {
                if (!Installed) return Category;
                return Enabled
                    ? ("Installed " + (String.IsNullOrEmpty(InstalledTag) ? "" : "(" + InstalledTag + ") ") + "· Active")
                    : "Installed · Disabled";
            }
        }

        public string KeyBanner
        {
            get
            {
                return "Press in game: " + ActivationKey +
                    (String.IsNullOrEmpty(ControllerKey) ? "" : "   |   Controller: " + ControllerKey);
            }
        }
    }

    internal sealed class InstalledModRecord
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Repo { get; set; }
        public string Tag { get; set; }
        public bool Enabled { get; set; }
        public string InstalledUtc { get; set; }
        public string Sha256 { get; set; }
        public string ActivationKey { get; set; }
        public string ControllerKey { get; set; }
        public string ExtraKeys { get; set; }
        public string[] InstalledFiles { get; set; }
        public string[] BackupPairs { get; set; }
    }

    internal static class ModManager
    {
        private const long MaxModArchiveBytes = 256L * 1024 * 1024;
        private const string ManifestFile = ".larp-control-modstore.json";
        private const string TrainerFlagFile = ".larp-control-trainer.flag";
        private static readonly Regex HexSha = new Regex("^[a-f0-9]{64}$", RegexOptions.IgnoreCase);

        public static List<ModStoreItem> Catalog(string larp)
        {
            var items = new List<ModStoreItem>
            {
                new ModStoreItem
                {
                    Id = "kerosene",
                    Name = "Kerosene Story-Mode Mod Menu & Trainer",
                    Category = "Mod Menu",
                    Author = "ACDevkit",
                    Repo = "ACDevkit/Kerosene",
                    AssetPattern = @"(?i)larp.*\.zip$",
                    Kind = ModInstallKind.LarpRootOverlay,
                    ActivationKey = "F5",
                    ControllerKey = "RB + D-Pad Left",
                    ExtraKeys = "F4: Ghost Observer  ·  F11: Noclip  ·  F12: First Person  ·  F8: Clean Recording",
                    CompatibilityNote = "Verified for LARP / LarpCity (GTA VI 1.0.2.1)",
                    Description = "Full story-mode menu with 300+ vehicles, 2,319 peds, wardrobe on any ped, 310 playable animals, bodyguards, noclip, freecam, cash/wanted locks, and addon .asi support.",
                    InstallSummary = "Extracts bin\\xinput1_4.dll into Larp\\bin\\ and ViceHook.dll, Kerosene.asi, plus Kerosene\\ into Larp\\mods\\."
                },
                new ModStoreItem
                {
                    Id = "chiev-vi",
                    Name = "Chiev VI Story-Mode Trainer",
                    Category = "Mod Menu",
                    Author = "Lechefdev",
                    Repo = "Lechefdev/chiev-vi",
                    AssetPattern = @"(?i)Chiev-VI.*\.zip$",
                    Kind = ModInstallKind.ShviDualFolder,
                    ActivationKey = "F4",
                    ControllerKey = "RB + D-Pad Left",
                    ExtraKeys = "Numpad 8/2: Up/Down  ·  Numpad 4/6: Adjust  ·  Numpad 5: Select  ·  Numpad 0: Back",
                    CompatibilityNote = "Verified for LARP 1.1.8 to 1.3.0",
                    Description = "Open-source ScriptHook VI trainer featuring vehicle spawning & max tuning, police controls, body/gym ranks, waypoint teleport, noclip, and all weather states.",
                    InstallSummary = "Places shvi_core.dll into Larp\\mods\\ and extracts shvi\\ (trainer.asi, settings, natives) into your GTA VI game folder."
                },
                new ModStoreItem
                {
                    Id = "m0-mod-menu",
                    Name = "M0 Mod Menu, DX12 Auto-Tuner & Showroom",
                    Category = "Mod Menu + Performance",
                    Author = "AntiDajjal",
                    Repo = "AntiDajjal/m0-mod-menu",
                    AssetPattern = @"(?i)(Manual.*\.zip|\.zip)$",
                    Kind = ModInstallKind.M0Manual,
                    ActivationKey = "Insert (Boost Menu)  /  F4 (GTA VI Trainer)",
                    ControllerKey = "Mouse Hover & Click + Keyboard",
                    ExtraKeys = "Shift + Insert: Toggle DLSS 5 Neural Engine  ·  Right-Click: Back",
                    CompatibilityNote = "Built specifically for LARP (chains existing dxgi.dll automatically)",
                    Description = "All-in-one LARP DX12 performance auto-tuner, DLSS 4.5/5 & FSR manager, live 3D vehicle showroom, weapon previews, trainer, and protagonist swap.",
                    InstallSummary = "Installs dxgi.dll to Larp\\bin\\dxgi.dll (chaining any existing dxgi.dll as dxgi_chain.dll) and trainer data to Larp\\M0ModMenu\\trainer\\."
                },
                new ModStoreItem
                {
                    Id = "vise-menu",
                    Name = "VISE (VI Script Extender & Luau Trainer)",
                    Category = "Mod Menu + Script Loader",
                    Author = "letilav0",
                    Repo = "letilav0/VISE",
                    AssetPattern = @"(?i)\.zip$",
                    Kind = ModInstallKind.BinFolderExtract,
                    ActivationKey = "F4",
                    ControllerKey = "Keyboard / Gamepad Navigation",
                    ExtraKeys = "Loads C/C++ .asi plugins and Luau gameplay scripts automatically at launch",
                    CompatibilityNote = "Compatible with CNF / LARP bin\\ layout",
                    Description = "Open C/C++ (.asi) and Luau modding framework for GTA VI story mode with an integrated trainer menu for vehicles, player cheats, and custom Luau scripts.",
                    InstallSummary = "Extracts VISE runtime files and Luau script folders directly into Larp\\bin\\."
                },
                new ModStoreItem
                {
                    Id = "vicehook-vicemenu",
                    Name = "ViceHook SDK + ViceMenu Trainer & Console",
                    Category = "Mod Menu + Script Hook",
                    Author = "0x000NULL",
                    Repo = "0x000NULL/vicehook",
                    AssetPattern = @"(?i)ViceHook-.*\.zip$",
                    Kind = ModInstallKind.ViceHookMods,
                    ActivationKey = "F4 (ViceMenu)  /  ` (Native Console)",
                    ControllerKey = "RB + D-Pad Right",
                    ExtraKeys = "Insert: Hot-reload .asi plugins live  ·  Numpad 8/2/4/6/5/0 (NumLock On)",
                    CompatibilityNote = "Binds 6,820 natives on 1.0.2.1; loads via Larp\\mods\\",
                    Description = "GTA VI script hook, .asi plugin loader, live native call tracer/console, and ViceMenu story trainer (player, weapons, vehicle, teleport, time, weather).",
                    InstallSummary = "Extracts ViceHook.dll and ViceMenu.asi into Larp\\mods\\."
                },
                new ModStoreItem
                {
                    Id = "protagonist-swap",
                    Name = "Protagonist Swap Mod (312 Playable Characters)",
                    Category = "Character Mod",
                    Author = "Sweet-Victory",
                    Repo = "Sweet-Victory/protagonist-swap-mod",
                    AssetPattern = @"(?i)(\.zip|winmm\.dll)$",
                    Kind = ModInstallKind.BinProxyWinmm,
                    ActivationKey = "F5",
                    ControllerKey = "RB + D-Pad Right",
                    ExtraKeys = "Up/Down: Select Row  ·  Left/Right: Main Cast  ·  Enter / A: Search 312 Characters",
                    CompatibilityNote = "Designed for CNF / LARP 1.0.2.1 (do not combine with Menyoo Wear Appearance)",
                    Description = "Replace Lucia or Jason independently with any of 312 story characters, including searchable groups, recent picks, and character outfit variants.",
                    InstallSummary = "Installs the LARP proxy DLL as Larp\\bin\\winmm.dll (backs up any existing winmm.dll)."
                },
                new ModStoreItem
                {
                    Id = "kerosene-multi",
                    Name = "Kerosene Multi (Free-Roam Co-Op Lobbies)",
                    Category = "Multiplayer Mod",
                    Author = "Satanas1275",
                    Repo = "Satanas1275/Kerosene-multiplayer",
                    AssetPattern = @"(?i)(\.zip|Multi\.asi)$",
                    Kind = ModInstallKind.ViceHookMods,
                    ActivationKey = "1",
                    ControllerKey = "Keyboard '1' to open Lobby Panel",
                    ExtraKeys = "Toggle enabled=1 in the '1' menu to host a 6-letter private code or join public lobbies",
                    CompatibilityNote = "Requires ViceHook.dll (included with Kerosene or ViceHook)",
                    Description = "Free-roam co-op plugin for ViceHook/Kerosene that syncs lobby players, nearby driven vehicles, pedestrians, time of day, weather, and wanted levels.",
                    InstallSummary = "Places Multi.asi and Multi\\settings.ini into Larp\\mods\\ next to ViceHook.dll."
                },
                new ModStoreItem
                {
                    Id = "vi-ultrawide",
                    Name = "VI-Ultrawide (21:9, 32:9, FOV & HUD Scaling)",
                    Category = "Graphics & Camera Mod",
                    Author = "outcome",
                    Repo = "outcome/VI-Ultrawide",
                    AssetPattern = @"(?i)(dxgi\.dll|\.zip)$",
                    Kind = ModInstallKind.BinProxyDxgi,
                    ActivationKey = "Automatic on Launch (No Key Needed)",
                    ControllerKey = "Always Active",
                    ExtraKeys = "Edit fov_scale (0.5-2.0) and hud_scale (0.8-2.0) in uw-options.ini beside larp.exe",
                    CompatibilityNote = "Tested on CNF / LARP (Series S & X); auto-chains into VI-DLL-Loader if installed",
                    Description = "Unlocks any resolution from 640x360 to 7680x4320 (21:9, 32:9, 16:10), fixes 3D/cutscene aspect stretching, scales FOV, and preserves 4K HUD proportions.",
                    InstallSummary = "Installs into Larp\\bin\\DLL_Loader\\dlls\\VI-Ultrawide.dll if VI-DLL-Loader is present, otherwise Larp\\bin\\dxgi.dll."
                },
                new ModStoreItem
                {
                    Id = "vi-dll-loader",
                    Name = "VI-DLL-Loader (Multi-Mod Proxy Manager)",
                    Category = "Mod Loader",
                    Author = "outcome",
                    Repo = "outcome/VI-DLL-Loader",
                    AssetPattern = @"(?i)(winmm\.dll|\.zip)$",
                    Kind = ModInstallKind.BinProxyWinmm,
                    ActivationKey = "Automatic on Launch (No Key Needed)",
                    ControllerKey = "Always Active",
                    ExtraKeys = "Manage per-DLL toggles in Larp\\bin\\DLL_Loader\\config.ini and logs in DLL_Loader.log",
                    CompatibilityNote = "Verified for CNF / LARP, VIctory, PengVIn, and Leonida",
                    Description = "Lightweight winmm.dll proxy beside larp.exe that loads multiple mod DLLs from DLL_Loader\\dlls\\ and centralizes their .ini files in DLL_Loader\\configs\\.",
                    InstallSummary = "Places winmm.dll and DLL_Loader\\dlls\\ + configs\\ inside Larp\\bin\\."
                },
                new ModStoreItem
                {
                    Id = "fro-trainer",
                    Name = "FRO Trainer (9,987 Wardrobe Items & World Flood)",
                    Category = "Mod Menu",
                    Author = "fraustiz",
                    Repo = "fraustiz/fro-trainer",
                    AssetPattern = @"(?i)(\.zip|trainer\.asi)$",
                    Kind = ModInstallKind.ShviDualFolder,
                    ActivationKey = "F4",
                    ControllerKey = "RB + D-Pad Left",
                    ExtraKeys = "Numpad 8/2/4/6/5/0  ·  Includes Menyoo DX12 experimental sea-level, tuning & wardrobe",
                    CompatibilityNote = "Runs on ScriptHook VI (shares [GameDir]\\shvi\\trainer.asi slot with Chiev VI)",
                    Description = "Story-mode trainer featuring full vehicle catalog, BuckMe bank caps, 9,987 clothing items, 1,458 tattoos, sea-level flood/drain (-50m to +120m), and 34-part tuning.",
                    InstallSummary = "Installs trainer.asi into [GameDir]\\shvi\\ (and shvi_core.dll into Larp\\mods\\ if present in archive)."
                },
                new ModStoreItem
                {
                    Id = "scripthook-vi",
                    Name = "ScriptHook VI Core Runtime & SDK",
                    Category = "Script Hook",
                    Author = "modpapi",
                    Repo = "modpapi/scripthook-vi",
                    AssetPattern = @"(?i)\.zip$",
                    Kind = ModInstallKind.ShviDualFolder,
                    ActivationKey = "Automatic Loader (F4 if sample trainer included)",
                    ControllerKey = "Automatic",
                    ExtraKeys = "Writes startup diagnostics to [GameDir]\\shvi\\shvi.log",
                    CompatibilityNote = "Core runtime for .asi plugins targeting Scarlett 1.0.2.1",
                    Description = "Native script hook and C/C++ runtime for GTA VI 1.0.2.1 that executes .asi plugins inside [GameDir]\\shvi\\plugins\\.",
                    InstallSummary = "Places shvi_core.dll in Larp\\mods\\ and initializes [GameDir]\\shvi\\plugins\\."
                },
                new ModStoreItem
                {
                    Id = "first-person-native",
                    Name = "First-Person Native Camera, FOV & Wheel Pack",
                    Category = "Camera & Input Mod",
                    Author = "ChuangHoward902",
                    Repo = "ChuangHoward902/first-person-native",
                    AssetPattern = @"(?i)(\.zip|\.asi)$",
                    Kind = ModInstallKind.ShviPlugin,
                    ActivationKey = "F5 (Control Menu)  /  F8 (Disable Vehicle FP)",
                    ControllerKey = "Steering Wheel / Keyboard",
                    ExtraKeys = "Press F8 immediately if vehicle cockpit camera clips; requires shvi_core.dll",
                    CompatibilityNote = "Experimental on LARP (tested upstream on ReVIctory + ScriptHook VI)",
                    Description = "Native camera capture first-person plugin, custom FOV override, and steering wheel control plugin for ScriptHook VI.",
                    InstallSummary = "Extracts first_person_native.asi (.ini) and control_menu.asi into [GameDir]\\shvi\\plugins\\."
                },
                new ModStoreItem
                {
                    Id = "vise-gameplay-pack",
                    Name = "VISE Story Script Pack (Autosave, EarnedIt, Nap Mod)",
                    Category = "Gameplay Mods",
                    Author = "RParagon",
                    Repo = "RParagon/Launcher-do-rafa",
                    AssetPattern = @"(?i)\.zip$",
                    Kind = ModInstallKind.ExternalTool,
                    ActivationKey = "F4 (Open VISE -> Scripts)",
                    ControllerKey = "Via VISE Menu",
                    ExtraKeys = "Toggles Autosave, EarnedIt progression, and Nap Mod inside VISE",
                    CompatibilityNote = "Companion script bundle for letilav0/VISE",
                    Description = "Community story-mode Luau gameplay scripts bundled with Launcher-do-rafa for VISE: configurable Autosave, EarnedIt economy tweaks, and Nap time-skip.",
                    InstallSummary = "Downloads release bundle into Larp\\mods\\tools\\vise-gameplay-pack\\ and copies any .lua/.luau scripts to Larp\\bin\\scripts\\."
                },
                new ModStoreItem
                {
                    Id = "larp-builtin-trainer",
                    Name = "LARP Native Trainer & Built-in Camera/HUD Suite",
                    Category = "Built-in Trainer",
                    Author = "LarpCity",
                    Repo = "larpcity/larp",
                    AssetPattern = "",
                    Kind = ModInstallKind.BuiltInTrainer,
                    ActivationKey = "F10 (LARP Menu)  /  F7 (First Person)  /  F9 (FPS)",
                    ControllerKey = "Z-ROX Trainer Hold (when LARP_TRAINER=1 is active)",
                    ExtraKeys = "F6: Release Mouse Cursor  ·  Alt + Enter: Fullscreen Toggle",
                    CompatibilityNote = "100% Native to LarpCity v1.3.0 (zero external DLLs)",
                    Description = "Activates LARP's built-in runtime trainer flag (LARP_TRAINER=1) via user.env and documents all built-in LarpCity in-game overlay and camera hotkeys.",
                    InstallSummary = "Writes LARP_TRAINER=1 to Larp\\user.env and Larp\\mods\\.larp-control-trainer.flag (preserved across LARP updates)."
                },
                new ModStoreItem
                {
                    Id = "gta6master",
                    Name = "GTAVI Master (External D3D11 Trainer & Lua 5.4)",
                    Category = "External Trainer",
                    Author = "oakboat",
                    Repo = "oakboat/gta6master",
                    AssetPattern = @"(?i)\.zip$",
                    Kind = ModInstallKind.ExternalTool,
                    ActivationKey = "F5  or  Insert  (after clicking Inject DLL)",
                    ControllerKey = "Draggable Win32/D3D11 Window + Mouse",
                    ExtraKeys = "Esc: Close Menu  ·  Custom Lua 5.4 tabs load from %LOCALAPPDATA%\\gta6master\\scripts",
                    CompatibilityNote = "External window injector (built for VIctory 1.0.2.1; experimental on LARP)",
                    Description = "Separate DPI-aware Win32/D3D11 trainer window with stamina multipliers, 8-tyre repair, tracker removal, weather hashes, and live Lua 5.4 native scripting.",
                    InstallSummary = "Extracts gta6master.exe, gta6master.dll, and sample Lua scripts to Larp\\mods\\tools\\gta6master\\."
                },
                new ModStoreItem
                {
                    Id = "viper-framework",
                    Name = "VIper Standalone Rust Mod Framework & Trainer",
                    Category = "Standalone Framework",
                    Author = "viper-community",
                    Repo = "viper-community/viper",
                    AssetPattern = @"(?i)viper.*\.zip$",
                    Kind = ModInstallKind.GameFolderTool,
                    ActivationKey = "F4 (Trainer)  /  F5 (Car)  /  F6 (Weapons)  /  F9 (God Mode)",
                    ControllerKey = "Keyboard Hotkeys (Customizable in viper.toml)",
                    ExtraKeys = "F7: Clear Wanted  ·  F8: Never Wanted  ·  F10: Companion  ·  F11: Prop  ·  F12: Entity Inspector",
                    CompatibilityNote = "Standalone runner launched via viper.exe in game folder (does not alter game_scarlett_master.exe)",
                    Description = "Rust modding framework with sub-second hot-reload, built-in trainer hotkeys, companion/prop spawning, and entity Raycast inspector.",
                    InstallSummary = "Extracts viper.exe and viper.toml into Larp\\mods\\tools\\viper\\ (copy to game folder when running standalone)."
                }
            };

            var installed = ReadManifest(larp);
            bool trainerOn = IsTrainerEnabled(larp);
            foreach (var item in items)
            {
                if (item.Kind == ModInstallKind.BuiltInTrainer)
                {
                    item.Installed = trainerOn;
                    item.Enabled = trainerOn;
                    item.InstalledTag = trainerOn ? "LARP_TRAINER=1" : "";
                    continue;
                }
                var rec = installed.FirstOrDefault(r => String.Equals(r.Id, item.Id, StringComparison.OrdinalIgnoreCase));
                if (rec != null)
                {
                    item.Installed = true;
                    item.Enabled = rec.Enabled;
                    item.InstalledTag = rec.Tag;
                }
            }
            return items;
        }

        public static bool IsTrainerEnabled(string larp)
        {
            return Engine.IsLarp(larp) && File.Exists(Path.Combine(larp, "mods", TrainerFlagFile));
        }

        public static InstalledModRecord DownloadAndInstall(string larp, ModStoreItem item, Action<string> progress)
        {
            if (!Engine.IsLarp(larp)) throw new IOException("Select a valid LARP installation before installing mods.");
            Engine.EnsureClosed();
            Engine.CheckPath(larp);

            if (item.Kind == ModInstallKind.BuiltInTrainer)
            {
                SetBuiltInTrainer(larp, true);
                return new InstalledModRecord
                {
                    Id = item.Id, Name = item.Name, Repo = item.Repo, Tag = "Built-in",
                    Enabled = true, ActivationKey = item.ActivationKey, ControllerKey = item.ControllerKey, ExtraKeys = item.ExtraKeys,
                    InstalledFiles = new string[0], BackupPairs = new string[0]
                };
            }

            string gameDir = ReadGameDir(larp);
            if ((item.Kind == ModInstallKind.ShviDualFolder || item.Kind == ModInstallKind.ShviPlugin) &&
                (String.IsNullOrWhiteSpace(gameDir) || !File.Exists(Path.Combine(gameDir, "game_scarlett_master.exe"))))
            {
                throw new IOException("Set your GTA VI game folder (with game_scarlett_master.exe) under Play -> Choose game folder before installing ScriptHook VI mods.");
            }

            var records = ReadManifest(larp);
            var existing = records.FirstOrDefault(r => String.Equals(r.Id, item.Id, StringComparison.OrdinalIgnoreCase));
            if (existing != null) Uninstall(larp, item.Id);
            records = ReadManifest(larp);

            progress("Querying GitHub releases for " + item.Repo + "…");
            GitRelease release;
            GitAsset asset = ResolveGitHubAsset(item.Repo, item.AssetPattern, out release);
            if (asset == null)
                throw new IOException("No prebuilt Windows binary asset matched on " + item.Repo + "/releases. Open GitHub from the button on the right to inspect source builds.");

            string stageDir = Path.Combine(Engine.Settings, "mod-stage-" + Guid.NewGuid().ToString("N").Substring(0, 10));
            Directory.CreateDirectory(stageDir);
            string downloadPath = Path.Combine(stageDir, SafeFileName(asset.name));

            try
            {
                progress("Downloading " + asset.name + " (" + Math.Max(1, asset.size / 1024) + " KB)…");
                DownloadAsset(asset.browser_download_url, downloadPath, asset.size);

                string actualSha = ReleaseEngine.Hash(downloadPath);
                string expectedSha = (asset.digest ?? "").Replace("sha256:", "").Trim();
                if (HexSha.IsMatch(expectedSha) && !String.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Downloaded mod archive failed GitHub SHA-256 verification.");

                progress("Installing " + item.Name + " into LARP…");
                var installedFiles = new List<string>();
                var backups = new List<string>();
                ApplyRecipe(larp, gameDir, item, downloadPath, stageDir, installedFiles, backups);

                var record = new InstalledModRecord
                {
                    Id = item.Id,
                    Name = item.Name,
                    Repo = item.Repo,
                    Tag = release.tag_name ?? "latest",
                    Enabled = true,
                    InstalledUtc = DateTime.UtcNow.ToString("o"),
                    Sha256 = actualSha,
                    ActivationKey = item.ActivationKey,
                    ControllerKey = item.ControllerKey,
                    ExtraKeys = item.ExtraKeys,
                    InstalledFiles = installedFiles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                    BackupPairs = backups.ToArray()
                };
                records.Add(record);
                WriteManifest(larp, records);
                return record;
            }
            finally
            {
                if (Directory.Exists(stageDir))
                    try { Directory.Delete(stageDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        public static void SetEnabled(string larp, string modId, bool enable)
        {
            if (!Engine.IsLarp(larp)) throw new IOException("Select a valid LARP installation first.");
            Engine.EnsureClosed();
            if (modId == "larp-builtin-trainer") { SetBuiltInTrainer(larp, enable); return; }

            var records = ReadManifest(larp);
            var rec = records.FirstOrDefault(r => String.Equals(r.Id, modId, StringComparison.OrdinalIgnoreCase));
            if (rec == null || rec.Enabled == enable) return;

            string holdRoot = Path.Combine(larp, "mods", "disabled", rec.Id);
            for (int i = 0; i < (rec.InstalledFiles ?? new string[0]).Length; i++)
            {
                string full = ResolveStoredPath(larp, rec.InstalledFiles[i]);
                string held = Path.Combine(holdRoot, i.ToString("000") + "_" + Path.GetFileName(full));
                if (!enable && File.Exists(full))
                {
                    Directory.CreateDirectory(holdRoot);
                    if (File.Exists(held)) File.Delete(held);
                    File.Move(full, held);
                }
                else if (enable && File.Exists(held))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    if (File.Exists(full)) File.Delete(full);
                    File.Move(held, full);
                }
            }
            if (enable && Directory.Exists(holdRoot))
                try { Directory.Delete(holdRoot, true); } catch (IOException) { }

            rec.Enabled = enable;
            WriteManifest(larp, records);
        }

        public static void Uninstall(string larp, string modId)
        {
            if (!Engine.IsLarp(larp)) throw new IOException("Select a valid LARP installation first.");
            Engine.EnsureClosed();
            if (modId == "larp-builtin-trainer") { SetBuiltInTrainer(larp, false); return; }

            var records = ReadManifest(larp);
            var rec = records.FirstOrDefault(r => String.Equals(r.Id, modId, StringComparison.OrdinalIgnoreCase));
            if (rec == null) return;

            string holdRoot = Path.Combine(larp, "mods", "disabled", rec.Id);
            if (Directory.Exists(holdRoot))
                try { Directory.Delete(holdRoot, true); } catch (IOException) { }

            foreach (string token in rec.InstalledFiles ?? new string[0])
            {
                string full = ResolveStoredPath(larp, token);
                if (File.Exists(full)) File.Delete(full);
            }

            foreach (string pair in rec.BackupPairs ?? new string[0])
            {
                string[] parts = pair.Split('|');
                if (parts.Length != 2) continue;
                string target = ResolveStoredPath(larp, parts[0]);
                string backup = ResolveStoredPath(larp, parts[1]);
                if (File.Exists(backup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(backup, target);
                }
            }

            records.RemoveAll(r => String.Equals(r.Id, modId, StringComparison.OrdinalIgnoreCase));
            WriteManifest(larp, records);
        }

        public static string ConflictWarning(string larp, ModStoreItem candidate)
        {
            var active = Catalog(larp).Where(m => m.Installed && m.Enabled && m.Id != candidate.Id).ToList();
            var warnings = new List<string>();
            foreach (var other in active)
            {
                if (candidate.ActivationKey.Contains("F4") && other.ActivationKey.Contains("F4"))
                    warnings.Add(other.Name + " also uses F4.");
                if (candidate.ActivationKey.Contains("F5") && other.ActivationKey.Contains("F5"))
                    warnings.Add(other.Name + " also uses F5.");
                if (candidate.Kind == ModInstallKind.ShviDualFolder && other.Kind == ModInstallKind.ShviDualFolder &&
                    candidate.Id != "scripthook-vi" && other.Id != "scripthook-vi")
                    warnings.Add(other.Name + " shares [GameDir]\\shvi\\trainer.asi (previous trainer.asi will be backed up).");
            }
            return warnings.Count == 0 ? null : String.Join(" ", warnings);
        }

        private static void ApplyRecipe(string larp, string gameDir, ModStoreItem item, string archivePath, string stageDir,
            List<string> installed, List<string> backups)
        {
            bool isZip = archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            string unpacked = Path.Combine(stageDir, "unpacked");
            if (isZip) ExtractSafeZip(archivePath, unpacked);

            switch (item.Kind)
            {
                case ModInstallKind.LarpRootOverlay:
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string rel = TrimRootPrefix(file.Substring(unpacked.Length + 1));
                        string top = rel.Split('\\')[0].ToLowerInvariant();
                        if (top != "bin" && top != "mods") continue;
                        PlaceFile(larp, gameDir, file, "LARP:" + rel, installed, backups, item.Id, false);
                    }
                    break;

                case ModInstallKind.M0Manual:
                    if (!isZip) throw new IOException("Expected a ZIP release for M0 Mod Menu.");
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        string rel = TrimRootPrefix(file.Substring(unpacked.Length + 1));
                        if (name.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase))
                            PlaceFile(larp, gameDir, file, @"LARP:bin\dxgi.dll", installed, backups, item.Id, true);
                        else if (name.Equals("rvas.json", StringComparison.OrdinalIgnoreCase) || name.Equals("names.json", StringComparison.OrdinalIgnoreCase))
                            PlaceFile(larp, gameDir, file, @"LARP:M0ModMenu\trainer\" + name, installed, backups, item.Id, false);
                        else if (rel.StartsWith(@"M0ModMenu\", StringComparison.OrdinalIgnoreCase))
                            PlaceFile(larp, gameDir, file, "LARP:" + rel, installed, backups, item.Id, false);
                    }
                    break;

                case ModInstallKind.ShviDualFolder:
                    if (!isZip)
                    {
                        PlaceFile(larp, gameDir, archivePath, @"GAME:shvi\" + Path.GetFileName(archivePath), installed, backups, item.Id, false);
                        break;
                    }
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        string rel = TrimRootPrefix(file.Substring(unpacked.Length + 1));
                        if (name.Equals("shvi_core.dll", StringComparison.OrdinalIgnoreCase))
                            PlaceFile(larp, gameDir, file, @"LARP:mods\shvi_core.dll", installed, backups, item.Id, false);
                        else if (rel.StartsWith(@"shvi\", StringComparison.OrdinalIgnoreCase))
                            PlaceFile(larp, gameDir, file, "GAME:" + rel, installed, backups, item.Id, false);
                        else if (name.Equals("trainer.asi", StringComparison.OrdinalIgnoreCase) ||
                                 name.Equals("trainer_settings.txt", StringComparison.OrdinalIgnoreCase) ||
                                 name.Equals("natives.bin", StringComparison.OrdinalIgnoreCase))
                            PlaceFile(larp, gameDir, file, @"GAME:shvi\" + name, installed, backups, item.Id, false);
                    }
                    Directory.CreateDirectory(Path.Combine(gameDir, "shvi", "plugins"));
                    break;

                case ModInstallKind.ShviPlugin:
                    Directory.CreateDirectory(Path.Combine(gameDir, "shvi", "plugins"));
                    if (!isZip)
                    {
                        PlaceFile(larp, gameDir, archivePath, @"GAME:shvi\plugins\" + Path.GetFileName(archivePath), installed, backups, item.Id, false);
                        break;
                    }
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext == ".asi" || ext == ".ini" || ext == ".toml")
                            PlaceFile(larp, gameDir, file, @"GAME:shvi\plugins\" + Path.GetFileName(file), installed, backups, item.Id, false);
                    }
                    break;

                case ModInstallKind.BinProxyDxgi:
                    bool hasDllLoader = File.Exists(Path.Combine(larp, "bin", "winmm.dll")) &&
                                        Directory.Exists(Path.Combine(larp, "bin", "DLL_Loader", "dlls"));
                    string dxgiSource = isZip
                        ? Directory.GetFiles(unpacked, "dxgi.dll", SearchOption.AllDirectories).FirstOrDefault()
                        : archivePath;
                    if (dxgiSource == null) throw new IOException("Release archive did not contain dxgi.dll.");
                    string dxgiTarget = hasDllLoader ? @"LARP:bin\DLL_Loader\dlls\VI-Ultrawide.dll" : @"LARP:bin\dxgi.dll";
                    PlaceFile(larp, gameDir, dxgiSource, dxgiTarget, installed, backups, item.Id, false);
                    break;

                case ModInstallKind.BinProxyWinmm:
                    if (!isZip)
                    {
                        PlaceFile(larp, gameDir, archivePath, @"LARP:bin\winmm.dll", installed, backups, item.Id, false);
                        break;
                    }
                    if (item.Id == "vi-dll-loader")
                    {
                        Directory.CreateDirectory(Path.Combine(larp, "bin", "DLL_Loader", "dlls"));
                        Directory.CreateDirectory(Path.Combine(larp, "bin", "DLL_Loader", "configs"));
                    }
                    string winmm = Directory.GetFiles(unpacked, "winmm.dll", SearchOption.AllDirectories).FirstOrDefault()
                        ?? Directory.GetFiles(unpacked, "*.dll", SearchOption.AllDirectories)
                            .FirstOrDefault(f => f.IndexOf("larp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                 f.IndexOf("cnf", StringComparison.OrdinalIgnoreCase) >= 0)
                        ?? Directory.GetFiles(unpacked, "*.dll", SearchOption.AllDirectories).FirstOrDefault();
                    if (winmm == null) throw new IOException("No compatible DLL found in the downloaded release.");
                    PlaceFile(larp, gameDir, winmm, @"LARP:bin\winmm.dll", installed, backups, item.Id, false);
                    break;

                case ModInstallKind.BinFolderExtract:
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string rel = TrimRootPrefix(file.Substring(unpacked.Length + 1));
                        string leaf = Path.GetFileName(rel);
                        if (leaf.Equals("larp.exe", StringComparison.OrdinalIgnoreCase) || leaf.Equals("launch.ps1", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string dest = rel.StartsWith(@"bin\", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(@"mods\", StringComparison.OrdinalIgnoreCase)
                            ? "LARP:" + rel
                            : @"LARP:bin\" + rel;
                        PlaceFile(larp, gameDir, file, dest, installed, backups, item.Id, false);
                    }
                    break;

                case ModInstallKind.ViceHookMods:
                    if (!isZip)
                    {
                        PlaceFile(larp, gameDir, archivePath, @"LARP:mods\" + Path.GetFileName(archivePath), installed, backups, item.Id, false);
                        break;
                    }
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        string name = Path.GetFileName(file);
                        if (name.Equals("ViceHook.dll", StringComparison.OrdinalIgnoreCase) || ext == ".asi")
                            PlaceFile(larp, gameDir, file, @"LARP:mods\" + name, installed, backups, item.Id, false);
                        else if (name.Equals("settings.ini", StringComparison.OrdinalIgnoreCase) && item.Id == "kerosene-multi")
                            PlaceFile(larp, gameDir, file, @"LARP:mods\Multi\settings.ini", installed, backups, item.Id, false);
                    }
                    break;

                case ModInstallKind.ExternalTool:
                case ModInstallKind.GameFolderTool:
                    string toolPrefix = @"LARP:mods\tools\" + item.Id + @"\";
                    if (!isZip)
                    {
                        PlaceFile(larp, gameDir, archivePath, toolPrefix + Path.GetFileName(archivePath), installed, backups, item.Id, false);
                        break;
                    }
                    foreach (string file in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
                    {
                        string rel = TrimRootPrefix(file.Substring(unpacked.Length + 1));
                        PlaceFile(larp, gameDir, file, toolPrefix + rel, installed, backups, item.Id, false);
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (item.Id == "vise-gameplay-pack" && (ext == ".lua" || ext == ".luau"))
                            PlaceFile(larp, gameDir, file, @"LARP:bin\scripts\" + Path.GetFileName(file), installed, backups, item.Id, false);
                    }
                    break;
            }

            if (installed.Count == 0)
                throw new IOException("The release archive structure did not match expected mod files. Use 'View on GitHub' to review the upstream asset.");
        }

        private static void PlaceFile(string larp, string gameDir, string sourceFile, string logicalDest,
            List<string> installed, List<string> backups, string modId, bool chainDxgi)
        {
            string fullDest = ResolveStoredPath(larp, logicalDest, gameDir);
            string leaf = Path.GetFileName(fullDest);
            if (leaf.Equals("larp.exe", StringComparison.OrdinalIgnoreCase) ||
                leaf.Equals("game_scarlett_master.exe", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Refusing to overwrite core executable: " + leaf);

            Directory.CreateDirectory(Path.GetDirectoryName(fullDest));
            if (File.Exists(fullDest))
            {
                if (chainDxgi && leaf.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase))
                {
                    string chainToken = @"LARP:bin\dxgi_chain.dll";
                    string chainFull = ResolveStoredPath(larp, chainToken, gameDir);
                    File.Copy(fullDest, chainFull, true);
                    backups.Add(logicalDest + "|" + chainToken);
                }
                else
                {
                    string bakToken = logicalDest + ".larpcontrol-" + modId + ".bak";
                    string bakFull = ResolveStoredPath(larp, bakToken, gameDir);
                    File.Copy(fullDest, bakFull, true);
                    backups.Add(logicalDest + "|" + bakToken);
                }
            }
            File.Copy(sourceFile, fullDest, true);
            installed.Add(logicalDest);
        }

        private static GitAsset ResolveGitHubAsset(string repo, string pattern, out GitRelease chosenRelease)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var candidates = new List<GitRelease>();
            try
            {
                candidates.Add(json.Deserialize<GitRelease>(FetchText("https://api.github.com/repos/" + repo + "/releases/latest")));
            }
            catch (WebException) { }

            if (candidates.Count == 0 || candidates[0] == null)
            {
                var list = json.Deserialize<GitRelease[]>(FetchText("https://api.github.com/repos/" + repo + "/releases?per_page=10"));
                if (list != null) candidates.AddRange(list.Where(r => r != null && !r.draft));
            }

            var rx = new Regex(String.IsNullOrEmpty(pattern) ? @"\.zip$" : pattern, RegexOptions.IgnoreCase);
            foreach (var rel in candidates)
            {
                if (rel == null || rel.assets == null) continue;
                var match = rel.assets.FirstOrDefault(a => a != null && a.size > 0 && a.size <= MaxModArchiveBytes &&
                    rx.IsMatch(a.name ?? "") &&
                    (a.name ?? "").IndexOf("linux", StringComparison.OrdinalIgnoreCase) < 0 &&
                    (a.name ?? "").IndexOf("ps5", StringComparison.OrdinalIgnoreCase) < 0);
                if (match == null)
                {
                    match = rel.assets.FirstOrDefault(a => a != null && a.size > 0 && a.size <= MaxModArchiveBytes &&
                        ((a.name ?? "").EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                         (a.name ?? "").EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                         (a.name ?? "").EndsWith(".asi", StringComparison.OrdinalIgnoreCase)) &&
                        (a.name ?? "").IndexOf("victory-darner", StringComparison.OrdinalIgnoreCase) < 0 &&
                        (a.name ?? "").IndexOf("linux", StringComparison.OrdinalIgnoreCase) < 0);
                }
                if (match != null)
                {
                    chosenRelease = rel;
                    return match;
                }
            }
            chosenRelease = null;
            return null;
        }

        private static HttpWebResponse OpenGitHubRequest(string url)
        {
            Uri parsed;
            if (!Uri.TryCreate(url, UriKind.Absolute, out parsed) || parsed.Scheme != Uri.UriSchemeHttps)
                throw new IOException("Blocked non-HTTPS download URL.");
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(parsed);
            req.UserAgent = "LARP-Control/3.1.2";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 30000;
            req.MaximumAutomaticRedirections = 5;
            return (HttpWebResponse)req.GetResponse();
        }

        private static string FetchText(string url)
        {
            using (var resp = OpenGitHubRequest(url))
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private static void DownloadAsset(string url, string destination, long expectedBytes)
        {
            using (var resp = OpenGitHubRequest(url))
            {
                if (resp.ResponseUri.Scheme != Uri.UriSchemeHttps)
                    throw new IOException("Redirected away from HTTPS during mod download.");
                using (var input = resp.GetResponseStream())
                using (var output = File.Create(destination))
                {
                    byte[] buffer = new byte[128 * 1024];
                    long total = 0;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > MaxModArchiveBytes || (expectedBytes > 0 && total > expectedBytes))
                            throw new InvalidDataException("Mod download exceeded expected size.");
                        output.Write(buffer, 0, read);
                    }
                }
            }
        }

        private static void ExtractSafeZip(string zipPath, string destination)
        {
            Directory.CreateDirectory(destination);
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                if (archive.Entries.Count > 1500) throw new InvalidDataException("Mod ZIP contains too many files.");
                long budget = 512L * 1024 * 1024;
                foreach (var entry in archive.Entries)
                {
                    string norm = entry.FullName.Replace('\\', '/').Trim('/');
                    if (norm.Length == 0 || entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")) continue;
                    if (!Engine.SafeEntry(norm)) continue;
                    budget -= entry.Length;
                    if (budget < 0) throw new InvalidDataException("Mod ZIP uncompressed size exceeds safety limit.");
                    string outPath = Path.Combine(destination, norm.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                    entry.ExtractToFile(outPath, true);
                }
            }
        }

        private static void SetBuiltInTrainer(string larp, bool enabled)
        {
            Directory.CreateDirectory(Path.Combine(larp, "mods"));
            string flag = Path.Combine(larp, "mods", TrainerFlagFile);
            string envFile = Path.Combine(larp, "user.env");
            if (enabled)
            {
                File.WriteAllText(flag, "LARP_TRAINER=1" + Environment.NewLine, Encoding.UTF8);
                string lines = File.Exists(envFile) ? File.ReadAllText(envFile) : "";
                if (lines.IndexOf("LARP_TRAINER", StringComparison.OrdinalIgnoreCase) < 0)
                    File.WriteAllText(envFile, (lines.TrimEnd() + Environment.NewLine + "LARP_TRAINER=1" + Environment.NewLine).TrimStart(), Encoding.UTF8);
            }
            else
            {
                if (File.Exists(flag)) File.Delete(flag);
                if (File.Exists(envFile))
                {
                    var kept = File.ReadAllLines(envFile)
                        .Where(l => !l.TrimStart().StartsWith("LARP_TRAINER", StringComparison.OrdinalIgnoreCase)).ToArray();
                    File.WriteAllLines(envFile, kept, Encoding.UTF8);
                }
            }
        }

        private static string TrimRootPrefix(string rel)
        {
            string[] parts = rel.Split('\\');
            if (parts.Length > 1 &&
                !parts[0].Equals("bin", StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals("mods", StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals("shvi", StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals("assets", StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals("M0ModMenu", StringComparison.OrdinalIgnoreCase))
            {
                return String.Join("\\", parts.Skip(1).ToArray());
            }
            return rel;
        }

        private static string ReadGameDir(string larp)
        {
            string cfg = Path.Combine(larp, "game-dir.txt");
            if (!File.Exists(cfg)) return null;
            string line = File.ReadLines(cfg).FirstOrDefault();
            return line == null ? null : line.Trim();
        }

        private static string ResolveStoredPath(string larp, string token, string gameDir = null)
        {
            if (token.StartsWith("GAME:", StringComparison.OrdinalIgnoreCase))
            {
                string g = gameDir ?? ReadGameDir(larp);
                if (String.IsNullOrWhiteSpace(g)) throw new IOException("Game folder is not configured.");
                return Path.Combine(g, token.Substring(5));
            }
            if (token.StartsWith("LARP:", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(larp, token.Substring(5));
            return Path.Combine(larp, token);
        }

        private static string SafeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return String.IsNullOrWhiteSpace(name) ? "mod-package.zip" : name;
        }

        private static string ManifestPath(string larp)
        {
            return Path.Combine(larp, "mods", ManifestFile);
        }

        private static List<InstalledModRecord> ReadManifest(string larp)
        {
            if (!Engine.IsLarp(larp) || !File.Exists(ManifestPath(larp))) return new List<InstalledModRecord>();
            try
            {
                var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                return json.Deserialize<List<InstalledModRecord>>(File.ReadAllText(ManifestPath(larp))) ?? new List<InstalledModRecord>();
            }
            catch { return new List<InstalledModRecord>(); }
        }

        private static void WriteManifest(string larp, List<InstalledModRecord> records)
        {
            Directory.CreateDirectory(Path.Combine(larp, "mods"));
            var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            string path = ManifestPath(larp);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json.Serialize(records), Encoding.UTF8);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
