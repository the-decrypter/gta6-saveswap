using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace SaveStudio
{
    internal sealed partial class Studio
    {
        private string[] catalogNames;
        private List<ModStoreItem> storeItems = new List<ModStoreItem>();
        private Dictionary<string, object> activeReport;
        private const string Sparkle = "WinSparkle.dll";
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_init();
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_cleanup();
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_check_update_with_ui();
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_set_appcast_url(string url);
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern int win_sparkle_set_eddsa_public_key(string key);
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode, ExactSpelling=true)] private static extern void win_sparkle_set_app_details(string company, string app, string version);
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_set_automatic_check_for_updates(int enabled);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CanClose();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RequestClose();
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_set_can_shutdown_callback(CanClose callback);
        [DllImport(Sparkle, CallingConvention=CallingConvention.Cdecl)] private static extern void win_sparkle_set_shutdown_request_callback(RequestClose callback);
        private CanClose canClose;
        private RequestClose requestClose;

        private void BindPro()
        {
            foreach (string target in new[] { "Editor", "Backup", "Store", "Home" })
            {
                string name = target;
                Click(name + "Rail", () => ShowPage(name));
            }
            Click("PlayRail", () => ShowPage("Launch"));
            Click("UpdateNav", () => ShowPage("Update"));
            Click("BackSettings", () => ShowPage("Home"));

            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog.txt")))
                catalogNames = reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            Get<TextBox>("StoreSearch").TextChanged += (_, __) => FilterCatalog();
            Get<ListBox>("Catalog").SelectionChanged += (_, __) => UpdateCatalogSelection();
            Get<ListBox>("ModStoreList").SelectionChanged += (_, __) => UpdateModDetail();

            Click("ModeRuntimeMods", () => SwitchStoreMode(false));
            Click("ModeSaveCheats", () => SwitchStoreMode(true));
            Click("OpenModsFolder", () =>
            {
                if (!Engine.IsLarp(larp)) throw new IOException("Choose a LARP installation first.");
                Directory.CreateDirectory(Path.Combine(larp, "mods"));
                OpenLocal(Path.Combine(larp, "mods"));
            });
            Click("ModGitHubBtn", () =>
            {
                var item = Get<ListBox>("ModStoreList").SelectedItem as ModStoreItem;
                if (item != null) Open(item.RepoUrl);
            });
            Click("ModInstallBtn", InstallSelectedMod);
            Click("ModToggleBtn", ToggleSelectedMod);
            Click("ModRemoveBtn", RemoveSelectedMod);

            Click("StoreApply", () =>
            {
                if (activeReport == null) { ShowPage("Editor"); return; }
                var row = SelectedUnlock();
                if (row != null) ReviewEdits(true, new Dictionary<string, object> { { "cheats", new[] { SaveBridge.Text(row, "id") } } });
            });

            RefreshModCatalog(null);

            var auto = Get<CheckBox>("AutoUpdate");
            string manual = Path.Combine(Engine.Settings, "manual-updates");
            auto.IsChecked = !File.Exists(manual);
            win_sparkle_set_app_details("the-decrypter", "Runtime Control", "3.3.0");
            win_sparkle_set_appcast_url("https://raw.githubusercontent.com/the-decrypter/runtime-control/main/appcast.xml");
            if (win_sparkle_set_eddsa_public_key("E4M1EhrtynQu9z59KDvzun7d1sGZ9oNLstuRbuop7vU=") != 1)
                throw new InvalidOperationException("Invalid update verification key.");
            win_sparkle_set_automatic_check_for_updates(auto.IsChecked == true ? 1 : 0);
            canClose = () => busy ? 0 : 1;
            requestClose = () => window.Dispatcher.BeginInvoke(new Action(window.Close));
            win_sparkle_set_can_shutdown_callback(canClose);
            win_sparkle_set_shutdown_request_callback(requestClose);
            win_sparkle_init();
            window.Closed += (_, __) => win_sparkle_cleanup();
            auto.Click += (_, __) =>
            {
                Directory.CreateDirectory(Engine.Settings);
                if (auto.IsChecked == true) File.Delete(manual); else File.WriteAllText(manual, "manual");
                win_sparkle_set_automatic_check_for_updates(auto.IsChecked == true ? 1 : 0);
            };
            Click("CheckApp", win_sparkle_check_update_with_ui);
        }

        private void SwitchStoreMode(bool saveCheats)
        {
            Get<FrameworkElement>("RuntimeModsView").Visibility = saveCheats ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("SaveCheatsView").Visibility = saveCheats ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("ModeRuntimeMods").Style = (Style)window.Resources[saveCheats ? "Button" : "Primary"];
            Get<Button>("ModeSaveCheats").Style = (Style)window.Resources[saveCheats ? "Primary" : "Button"];
            FilterCatalog();
        }

        private void RefreshModCatalog(string selectId)
        {
            storeItems = ModManager.Catalog(larp);
            FilterCatalog(selectId);
        }

        private void FilterCatalog(string selectId = null)
        {
            string query = Get<TextBox>("StoreSearch").Text.Trim();
            var modList = Get<ListBox>("ModStoreList");
            var filteredMods = storeItems.Where(m => query.Length == 0 ||
                (m.Name + " " + m.Category + " " + m.Author + " " + m.Description + " " + m.ActivationKey)
                .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            modList.ItemsSource = filteredMods;
            modList.SelectedItem = (selectId == null ? null : filteredMods.FirstOrDefault(m => m.Id == selectId))
                ?? (filteredMods.Count > 0 ? filteredMods[0] : null);
            UpdateModDetail();

            var cheatList = Get<ListBox>("Catalog");
            cheatList.ItemsSource = catalogNames.Where(n => n.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            cheatList.SelectedIndex = cheatList.Items.Count > 0 ? 0 : -1;
            UpdateCatalogSelection();
        }

        private void UpdateModDetail()
        {
            var item = Get<ListBox>("ModStoreList").SelectedItem as ModStoreItem;
            var installBtn = Get<Button>("ModInstallBtn");
            var toggleBtn = Get<Button>("ModToggleBtn");
            var removeBtn = Get<Button>("ModRemoveBtn");
            if (item == null)
            {
                Get<TextBlock>("ModDetailTitle").Text = "Select a mod or menu";
                Get<TextBlock>("ModDetailAuthor").Text = "";
                Get<TextBlock>("ModDetailKeys").Text = "";
                Get<TextBlock>("ModDetailExtraKeys").Text = "";
                Get<TextBlock>("ModDetailDesc").Text = "";
                Get<TextBlock>("ModDetailInstall").Text = "";
                Get<TextBlock>("ModDetailConflict").Text = "";
                installBtn.IsEnabled = toggleBtn.IsEnabled = removeBtn.IsEnabled = false;
                return;
            }

            Get<TextBlock>("ModDetailTitle").Text = item.Name;
            Get<TextBlock>("ModDetailAuthor").Text = item.Author + "  ·  github.com/" + item.Repo;
            Get<TextBlock>("ModDetailKeys").Text = "Keyboard: " + item.ActivationKey +
                (String.IsNullOrEmpty(item.ControllerKey) ? "" : Environment.NewLine + "Controller: " + item.ControllerKey);
            Get<TextBlock>("ModDetailExtraKeys").Text = item.ExtraKeys ?? "";
            Get<TextBlock>("ModDetailDesc").Text = item.Description;
            Get<TextBlock>("ModDetailInstall").Text = item.InstallSummary;
            string conflict = ModManager.ConflictWarning(larp, item);
            Get<TextBlock>("ModDetailConflict").Text = conflict == null ? "" : "Hotkey / slot note: " + conflict;

            installBtn.IsEnabled = Engine.IsLarp(larp);
            installBtn.Content = item.Kind == ModInstallKind.BuiltInTrainer
                ? (item.Installed ? "Trainer Active (LARP_TRAINER=1)" : "Enable Built-in Trainer")
                : (item.Installed ? "Re-download / Update" : "Download & Install");
            toggleBtn.IsEnabled = item.Installed;
            toggleBtn.Content = item.Enabled ? "Disable" : "Enable";
            removeBtn.IsEnabled = item.Installed;
        }

        private async void InstallSelectedMod()
        {
            var item = Get<ListBox>("ModStoreList").SelectedItem as ModStoreItem;
            if (item == null) return;

            string conflict = ModManager.ConflictWarning(larp, item);
            if (conflict != null)
            {
                if (Dialog("Hotkey or loader overlap", conflict + " Existing files are backed up automatically so you can disable or uninstall either mod anytime.",
                    null, new[] { "Continue install" }) != 1) return;
            }

            InstalledModRecord installed = null;
            await Run("Starting GitHub download for " + item.Name + "…", () =>
            {
                installed = ModManager.DownloadAndInstall(larp, item,
                    msg => window.Dispatcher.BeginInvoke(new Action(() => Status(msg))));
                return "Installed " + item.Name + " (" + installed.Tag + "). Press " + item.ActivationKey + " in game.";
            });

            RefreshModCatalog(item.Id);
            if (installed == null) return;

            var summaryBox = new TextBox
            {
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                Background = MakeBrush("#FFFFFF"),
                Foreground = MakeBrush("#192432"),
                Padding = new Thickness(10),
                Text = "Keyboard button:   " + item.ActivationKey + Environment.NewLine +
                       (String.IsNullOrEmpty(item.ControllerKey) ? "" : "Controller combo:  " + item.ControllerKey + Environment.NewLine) +
                       (String.IsNullOrEmpty(item.ExtraKeys) ? "" : Environment.NewLine + "Extra controls:" + Environment.NewLine + item.ExtraKeys + Environment.NewLine) +
                       Environment.NewLine + "LARP built-in keys (do not confuse with mod keys):" + Environment.NewLine +
                       "F10 = LARP Settings  ·  F9 = FPS Graph  ·  F7 = LARP First Person  ·  F6 = Free Mouse"
            };
            Dialog(item.Name + " is installed!",
                "Start GTA VI from Play (Series S or Series X), load into Story Mode, and use the controls below:",
                summaryBox, new[] { "Got it" });
        }

        private async void ToggleSelectedMod()
        {
            var item = Get<ListBox>("ModStoreList").SelectedItem as ModStoreItem;
            if (item == null || !item.Installed) return;
            bool next = !item.Enabled;
            await Run((next ? "Enabling " : "Disabling ") + item.Name + "…", () =>
            {
                ModManager.SetEnabled(larp, item.Id, next);
                return item.Name + (next ? " enabled. Press " + item.ActivationKey + " in game." : " disabled.");
            });
            RefreshModCatalog(item.Id);
        }

        private async void RemoveSelectedMod()
        {
            var item = Get<ListBox>("ModStoreList").SelectedItem as ModStoreItem;
            if (item == null || !item.Installed) return;
            if (Dialog("Uninstall " + item.Name + "?",
                "Remove all files installed by this mod and restore any backed-up proxy DLLs.",
                null, new[] { "Uninstall mod" }) != 1) return;
            await Run("Uninstalling " + item.Name + "…", () =>
            {
                ModManager.Uninstall(larp, item.Id);
                return "Uninstalled " + item.Name + " and restored previous files.";
            });
            RefreshModCatalog(item.Id);
        }

        private Dictionary<string, object> SelectedUnlock()
        {
            if (activeReport == null) return null;
            string name = Get<ListBox>("Catalog").SelectedItem as string;
            return SaveBridge.Rows(SaveBridge.Map(SaveBridge.Value(activeReport, "cheats")), "entries")
                .FirstOrDefault(row => String.Equals(SaveBridge.Text(row, "name"), name, StringComparison.OrdinalIgnoreCase));
        }

        private void UpdateCatalogSelection()
        {
            var button = Get<Button>("StoreApply");
            var row = SelectedUnlock();
            bool unlocked = row != null && Object.Equals(SaveBridge.Value(row, "unlocked"), true);
            button.Content = activeReport == null ? "Choose a save" : "Review unlock";
            button.IsEnabled = activeReport == null || (row != null && !unlocked);
            Get<TextBlock>("StoreHint").Text = activeReport == null ? "Open a story save to check availability." :
                unlocked ? "Already unlocked in this save." : row == null ? "Unavailable for this save." : "Experimental · " + Get<TextBlock>("EditorTitle").Text;
        }
    }
}
