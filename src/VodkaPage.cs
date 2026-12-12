using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SaveStudio
{
    internal sealed partial class Studio
    {
        private sealed class VodkaOptions
        {
            public string Version { get; set; }
            public string Game { get; set; }
            public bool Auto { get; set; }
            public string Console { get; set; }
            public string Budget { get; set; }
            public bool SkipIntro { get; set; }
        }

        private VodkaOptions vodka;
        private bool fillingVodka, checkingVodka;
        private static readonly string VodkaPreferences = Path.Combine(VodkaRuntime.Root, "launcher.json");

        private void BindVodka()
        {
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            vodka = new VodkaOptions();
            if (File.Exists(VodkaPreferences))
            {
                try { vodka = json.Deserialize<VodkaOptions>(File.ReadAllText(VodkaPreferences)) ?? vodka; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            Click("VodkaRail", () => ShowPage("Vodka"));
            Click("VodkaLatest", () => CheckVodka(false));
            Click("VodkaPlay", PlayVodka);
            Click("VodkaGame", () =>
            {
                string folder = Folder("Choose the folder containing game_scarlett_master.exe", vodka.Game ?? ConfiguredGame());
                if (folder == null) return;
                if (!File.Exists(Path.Combine(folder, "game_scarlett_master.exe")))
                    throw new IOException("This folder does not contain game_scarlett_master.exe.");
                vodka.Game = folder;
                SaveVodka();
                RefreshVodka();
            });
            Click("VodkaFiles", () => OpenLocal(VodkaRuntime.SharedFolder("")));
            Click("VodkaData", () => OpenLocal(VodkaRuntime.SharedFolder("data")));
            Click("VodkaMods", () => OpenLocal(VodkaRuntime.SharedFolder("mods")));
            Click("VodkaNotes", () => Open(VodkaRuntime.Releases));
            Get<ComboBox>("VodkaVersion").SelectionChanged += (_, __) =>
            {
                if (fillingVodka) return;
                vodka.Version = Get<ComboBox>("VodkaVersion").SelectedItem as string;
                SaveVodka();
                RefreshVodka();
            };
            Get<CheckBox>("VodkaAuto").Click += (_, __) =>
            {
                vodka.Auto = Get<CheckBox>("VodkaAuto").IsChecked == true;
                SaveVodka();
                if (vodka.Auto) CheckVodka(true);
            };
            Get<CheckBox>("VodkaAuto").IsChecked = vodka.Auto;
            Get<CheckBox>("VodkaIntro").IsChecked = vodka.SkipIntro;
            Get<ComboBox>("VodkaConsole").SelectedIndex = vodka.Console == "series-x" ? 1 : 0;
            Get<TextBox>("VodkaBudget").Text = vodka.Budget ?? "";
            var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
            timer.Tick += (_, __) => { if (vodka.Auto) CheckVodka(true); };
            window.ContentRendered += (_, __) => { timer.Start(); if (vodka.Auto) CheckVodka(true); };
            window.Closed += (_, __) => timer.Stop();
        }

        private void SaveVodka()
        {
            string temporary = Path.Combine(VodkaRuntime.SharedFolder(""), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temporary, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(vodka));
                if (File.Exists(VodkaPreferences)) File.Replace(temporary, VodkaPreferences, null);
                else File.Move(temporary, VodkaPreferences);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private string[] VodkaVersions()
        {
            if (!Directory.Exists(VodkaRuntime.Versions)) return new string[0];
            return Directory.GetDirectories(VodkaRuntime.Versions).Where(VodkaRuntime.Ready)
                .Select(Path.GetFileName).Where(tag => VodkaRuntime.ParseVersion(tag) != null)
                .OrderByDescending(VodkaRuntime.ParseVersion).ToArray();
        }

        private void RefreshVodka()
        {
            var list = Get<ComboBox>("VodkaVersion");
            var versions = VodkaVersions();
            fillingVodka = true;
            list.ItemsSource = versions;
            if (!versions.Contains(vodka.Version)) vodka.Version = versions.FirstOrDefault();
            list.SelectedItem = vodka.Version;
            fillingVodka = false;
            Get<TextBlock>("VodkaPath").Text = vodka.Game ?? ConfiguredGame() ?? "Choose your game folder";
            Get<Button>("VodkaPlay").IsEnabled = vodka.Version != null;
        }

        private async void CheckVodka(bool automatic)
        {
            if (busy || checkingVodka) return;
            checkingVodka = true;
            try
            {
                var versions = VodkaVersions();
                if (automatic && versions.Length != 0 && vodka.Version != null && vodka.Version != versions[0]) return;
                string selected = null;
                await Run("Checking official Vodka releases…", () =>
                {
                    var release = VodkaRuntime.Latest();
                    if (versions.Length != 0 && VodkaRuntime.ParseVersion(versions[0]) > VodkaRuntime.ParseVersion(release.tag_name))
                        return "The newest installed Vodka build is ahead of the upstream stable release.";
                    VodkaRuntime.Install(release, message => window.Dispatcher.BeginInvoke(new Action(() => Status(message))));
                    selected = release.tag_name;
                    return "Vodka " + selected + " is ready.";
                });
                if (selected == null) return;
                vodka.Version = selected;
                SaveVodka();
                if (page == "Vodka") RefreshVodka();
            }
            catch (Exception error) { Status(error.Message); }
            finally { checkingVodka = false; }
        }

        private void PlayVodka()
        {
            if (Process.GetProcessesByName("vodka").Any(p => { using (p) return !p.HasExited; }))
                throw new IOException("Close the running Vodka session before starting another.");
            Engine.EnsureClosed();
            string value = Get<TextBox>("VodkaBudget").Text.Trim();
            int number;
            if (value.Length > 0 && (!Int32.TryParse(value, out number) || number < 1 || number > 1048576))
                throw new IOException("Enter a positive streaming budget in MB or leave it blank for automatic.");
            vodka.Budget = value;
            vodka.SkipIntro = Get<CheckBox>("VodkaIntro").IsChecked == true;
            vodka.Console = Get<ComboBox>("VodkaConsole").SelectedIndex == 1 ? "series-x" : "series-s";
            var start = VodkaRuntime.Launch(vodka.Version, vodka.Game ?? ConfiguredGame(), vodka.Console,
                value.Length == 0 ? (int?)null : Int32.Parse(value), vodka.SkipIntro);
            SaveVodka();
            using (Process.Start(start)) { }
            Status("Started Vodka " + vodka.Version + ".");
        }
    }
}
