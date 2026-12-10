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
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog.txt")))
                catalogNames = reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Get<TextBox>("StoreSearch").TextChanged += (_, __) => FilterCatalog();
            Get<ListBox>("Catalog").SelectionChanged += (_, __) => UpdateCatalogSelection();
            Click("StoreApply", () =>
            {
                if (activeReport == null) { ShowPage("Editor"); return; }
                var row = SelectedUnlock();
                if (row != null) ReviewEdits(true, new Dictionary<string, object> { { "cheats", new[] { SaveBridge.Text(row, "id") } } });
            });
            FilterCatalog();
            var auto = Get<CheckBox>("AutoUpdate");
            string manual = Path.Combine(Engine.Settings, "manual-updates");
            auto.IsChecked = !File.Exists(manual);
            win_sparkle_set_app_details("the-decrypter", "LARP Control", "3.1.0");
            win_sparkle_set_appcast_url("https://raw.githubusercontent.com/the-decrypter/larp-control/main/appcast.xml");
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

        private void FilterCatalog()
        {
            string query = Get<TextBox>("StoreSearch").Text.Trim();
            var list = Get<ListBox>("Catalog");
            list.ItemsSource = catalogNames.Where(n => n.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
            UpdateCatalogSelection();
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
