using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using WinForms = System.Windows.Forms;

[assembly: AssemblyTitle("Runtime Control")]
[assembly: AssemblyProduct("Runtime Control")]
[assembly: AssemblyDescription("LarpCity updates, launch settings, GTA VI saves and diagnostics")]
[assembly: AssemblyVersion("3.3.0.0")]
[assembly: AssemblyFileVersion("3.3.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace SaveStudio
{
    internal sealed class BackupRow
    {
        public string Name { get; set; }
        public string Location { get; set; }
    }

    internal sealed class InstallationRow
    {
        public string Label { get; set; }
        public string Folder { get; set; }
    }

    internal sealed partial class Studio
    {
        private readonly Window window;
        private readonly List<string> installs = new List<string>();
        private readonly string preferences = Path.Combine(Engine.Settings, "larp-folder.txt");
        private readonly string installationList = Path.Combine(Engine.Settings, "installations.txt");
        private readonly string gpu = ReleaseEngine.GraphicsAdapter();
        private string larp = Engine.DefaultLarp;
        private string page = "Home";
        private bool busy, fillingInstallations;

        private Studio()
        {
            using (Stream markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("Studio.xaml"))
                window = (Window)XamlReader.Load(markup);
            try
            {
                using (Stream logoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                {
                    if (logoStream != null)
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.StreamSource = logoStream;
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.EndInit();
                        bmp.Freeze();
                        window.Icon = bmp;
                        var brandImg = Get<Image>("BrandLogo");
                        if (brandImg != null) { brandImg.Source = bmp; brandImg.Visibility = Visibility.Visible; Get<FrameworkElement>("BrandGlyph").Visibility = Visibility.Collapsed; }
                    }
                }
            }
            catch { }
            if (Directory.Exists(Engine.Downloads))
            {
                foreach (string dir in Directory.GetDirectories(Engine.Downloads, "larp-*"))
                {
                    if (Engine.IsLarp(dir)) installs.Add(dir);
                    foreach (string sub in Directory.GetDirectories(dir))
                        if (Engine.IsLarp(sub)) installs.Add(sub);
                }
            }
            if (Engine.IsLarp(Engine.DefaultLarp) && !installs.Contains(Engine.DefaultLarp, StringComparer.OrdinalIgnoreCase))
                installs.Add(Engine.DefaultLarp);
            if (installs.Count > 0) larp = installs[0];
            if (File.Exists(preferences))
            {
                try
                {
                    string previous = File.ReadAllText(preferences).Trim();
                    if (Engine.IsLarp(previous)) larp = previous;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            try
            {
                if (File.Exists(installationList))
                    installs.AddRange(File.ReadAllLines(installationList).Where(Engine.IsLarp));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            BindPro();
            Click("EditorNav", () => ShowPage("Editor"));
            Click("AboutNav", () => ShowPage("About"));
            Get<TextBox>("FindTool").TextChanged += (_, __) => FilterMenu();
            Click("BackupNav", () => ShowPage("Backup"));
            Click("LaunchNav", () => ShowPage("Launch"));
            Click("ReleaseNav", () => ShowPage("Release"));
            Click("ToolsNav", () => ShowPage("Tools"));
            Click("ChooseLarp", ChooseLarp);
            BindEditor();
            Click("SaveLabLink", () => Open("https://github.com/htsecurity/GTA-VI-Save-Lab"));
            Click("GarageLink", () => Open("https://github.com/NotHGM/save-garage"));
            Click("Restore", Restore);
            Click("Snapshot", Snapshot);
            Click("ConfigureGame", ConfigureGame);
            Click("SaveFps", SaveFps);
            Click("LaunchS", () => Launch("s"));
            Click("LaunchX", () => Launch("x"));
            Click("Logs", () => OpenLocal(Path.Combine(larp, "logs")));
            Click("CheckUpdates", CheckUpdates);
            Click("InstallRelease", InstallRelease);
            Click("ReleaseNotes", () =>
            {
                var release = Get<ListBox>("ReleaseList").SelectedItem as Release;
                Open(release == null ? ReleaseEngine.ReleasesPage : release.ReleasePage);
            });
            Click("OpenLarp", () => OpenLocal(larp));
            Click("OpenProfile", () => OpenLocal(Engine.Profile(larp)));
            Click("OpenCache", () => OpenLocal(Path.Combine(larp, "cache")));
            Click("OpenControls", () => OpenLocal(Path.Combine(larp, "controls.ini")));
            Click("OpenOptions", () => OpenLocal(Path.Combine(larp, "options.ini")));
            Click("OpenSettings", () =>
            {
                string s = Path.Combine(Engine.Profile(larp), "settings.ini");
                if (!File.Exists(s)) throw new IOException("settings.ini is created after saving graphics/audio options in-game. Use 'Edit options.ini' for LARP settings.");
                OpenLocal(s);
            });
            Click("CopyNvProfile", () =>
            {
                Clipboard.SetText(".\\bin\\larp.exe nv-profile --mb 2048");
                Status("Copied '.\\bin\\larp.exe nv-profile --mb 2048' to clipboard. Run in Administrator PowerShell inside your LARP folder.");
            });
            Click("RefreshLog", LoadLog);
            Click("ZipLogs", BundleLogs);
            Get<ListBox>("ReleaseList").SelectionChanged += (_, __) => UpdateReleaseInfo();
            Get<ComboBox>("Installations").SelectionChanged += (_, __) => SelectInstallation();
            Get<ComboBox>("Edition").SelectionChanged += (_, __) => ClearReleases();
            Get<CheckBox>("Previews").Checked += (_, __) => ClearReleases();
            Get<CheckBox>("Previews").Unchecked += (_, __) => ClearReleases();
            string edition = ReleaseEngine.EditionFor(gpu, ReleaseEngine.BuildEdition(ReleaseEngine.BuildBanner(larp)));
            Get<ComboBox>("Edition").SelectedIndex = edition == "AMD" ? 1 : edition == "Intel Arc" ? 2 : 0;
            Get<ListBox>("Backups").SelectionChanged += (_, __) =>
                Get<Button>("Restore").IsEnabled = Get<ListBox>("Backups").SelectedItem != null;
            BindSetupTools();
            BindController();
            BindVodka();
            UpdateSetup();
            BindRuntimeDashboard();
            window.Closing += (_, e) => { if (busy) e.Cancel = true; };
        }

        [STAThread]
        public static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            var app = new Application();
            var studio = new Studio();
#if STUDIO_VERIFY
            if (args.Length >= 2 && args[0] == "--preview")
                studio.window.ContentRendered += async (_, __) =>
                {
                    while (studio.busy) await Task.Delay(100);
                    if (args.Length == 3) studio.ShowPage(args[2]);
                    while (studio.busy) await Task.Delay(100);
                    if (args.Length == 3 && args[2] == "Editor")
                    {
                        var list = studio.Get<ListBox>("Slots");
                        if (list.Items.Count > 0 && list.SelectedItem == null) list.SelectedIndex = 0;
                        while (studio.busy) await Task.Delay(100);
                    }
                    studio.window.UpdateLayout();
                    studio.Capture(args[1]);
                    studio.window.Close();
                };
#endif
            if (args.Contains("--install-larp"))
                studio.window.ContentRendered += (_, __) => studio.DownloadInitialLarp();
            else if (args.Contains("--choose-larp") && !Engine.IsLarp(studio.larp))
                studio.window.ContentRendered += (_, __) => studio.ChooseLarpFromSetup();
            app.Run(studio.window);
        }

        private T Get<T>(string name) where T : class { return (T)window.FindName(name); }
        private static Brush MakeBrush(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
        private void Status(string text) { Get<TextBlock>("Status").Text = text; }
        private void FilterMenu()
        {
            string query = Get<TextBox>("FindTool").Text.Trim();
            int visible = 0;
            foreach (Button tile in Get<UniformGrid>("ToolTiles").Children)
            {
                bool match = query.Length == 0 || ((string)tile.Tag).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                tile.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match) visible++;
            }
            Get<TextBlock>("NoTools").Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        private void Click(string name, Action action)
        {
            Get<Button>(name).Click += (_, __) =>
            {
                if (busy) return;
                try { action(); }
                catch (Exception error) { Status(error.Message); }
            };
        }

        private void ShowPage(string name)
        {
            page = name;
            foreach (string tab in new[] { "Home", "Launch", "Release", "Editor", "Backup", "Tools", "About", "Store", "Update", "Vodka", "Dashboard", "Watch" })
            {
                Get<FrameworkElement>(tab + "Panel").Visibility = tab == page ? Visibility.Visible : Visibility.Collapsed;
            }
            string heading, subtitle;
            switch (name)
            {
                case "Dashboard": heading = "Runtimes"; subtitle = "Choose how to run your game."; break;
                case "Watch": heading = "Port Watch"; subtitle = "Community reports from PortWatch VI"; break;
                case "Vodka": heading = "Vodka"; subtitle = "Windows runtime by skuza-oss"; break;
                case "Store": heading = "Mod Store"; subtitle = "16 GitHub mod menus & gameplay mods with one-click install, plus 50 story-save unlocks."; break;
                case "Update": heading = "Launcher updates"; subtitle = ""; break;
                case "Home": heading = "Control panel"; subtitle = ""; break;
                case "Editor": heading = "Save Editor"; subtitle = "Edit local story progress, preview the changes, then save."; break;
                case "About": heading = "About LARP Control"; subtitle = "Project and editing engine credits."; break;
                case "Backup": heading = "Profile backups"; subtitle = "Create a restore point or bring back an earlier save profile."; break;
                case "Release": heading = "LARP updates"; subtitle = "Check official LarpCity builds and keep your previous installation."; break;
                case "Tools": heading = "Diagnostics"; subtitle = "Inspect your last session, open local files or bundle your logs."; break;
                default: heading = "Ready to play"; subtitle = "Choose a console profile and adjust your launch settings."; break;
            }
            Get<FrameworkElement>("SectionTitle").Visibility = page == "Home" ? Visibility.Collapsed : Visibility.Visible;
            bool isSubPage = new[] { "Release", "Tools", "Update", "About" }.Contains(name);
            Get<Button>("BackSettings").Visibility = isSubPage ? Visibility.Visible : Visibility.Collapsed;
            string activeRail = name == "Launch" ? "Play" : (new[] { "Editor", "Backup", "Store", "Home", "Vodka", "Dashboard", "Watch" }.Contains(name) ? name : "Home");
            foreach (string item in new[] { "Editor", "Backup", "Store", "Home", "Vodka", "Dashboard", "Watch" })
            {
                bool selected = item == activeRail;
                var btn = Get<Button>(item + "Rail");
                btn.Background = MakeBrush(selected ? "#D8E6F6" : "Transparent");
                btn.BorderBrush = MakeBrush(selected ? "#9BBCE0" : "Transparent");
            }
            Get<TextBlock>("Heading").Text = heading;
            Get<TextBlock>("Subheading").Text = subtitle;
            if (name == "Store") { RefreshModCatalog(null); UpdateCatalogSelection(); }
            if (name == "Vodka") RefreshVodka();
            if (name == "Backup") LoadBackups();
            if (name == "Launch") UpdateSetup();
            if (name == "Release") LoadInstallations();
            if (name == "Tools") LoadLog();
            if (name == "Editor") ReloadEditor();
        }

        private async Task Run(string message, Func<string> action)
        {
            busy = true;
            Get<Grid>("Main").IsEnabled = false;
            Get<Button>("ChooseLarp").IsEnabled = false;
            Status(message);
            try { Status(await Task.Run(action)); }
            catch (Exception error) { Status(error.Message); }
            finally
            {
                busy = false;
                Get<Grid>("Main").IsEnabled = true;
                Get<Button>("ChooseLarp").IsEnabled = true;
            }
        }

        private void LoadBackups()
        {
            var entries = Engine.Backups(larp).Select(p => new BackupRow
            {
                Name = BackupTime(p).ToString("MMM d, yyyy  •  h:mm:ss tt"),
                Location = p
            }).ToList();
            Get<ListBox>("Backups").ItemsSource = entries;
            Get<TextBlock>("BackupCount").Text = entries.Count == 1 ? "1 profile backup" : entries.Count + " profile backups";
            Get<TextBlock>("EmptyBackups").Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static DateTime BackupTime(string path)
        {
            string name = Path.GetFileName(path);
            DateTime created;
            return name.Length >= 23 && DateTime.TryParseExact(name.Substring(0, 23), "yyyy-MM-dd_HH-mm-ss-fff",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out created) ? created : Directory.GetCreationTime(path);
        }

        private string Folder(string description, string initial)
        {
            using (var picker = new WinForms.FolderBrowserDialog
            {
                Description = description, SelectedPath = initial, ShowNewFolderButton = false
            })
                return picker.ShowDialog() == WinForms.DialogResult.OK ? picker.SelectedPath : null;
        }

        private void ChooseLarp()
        {
            string chosen = Folder("Choose the LARP folder with series-s.cmd and series-x.cmd", larp);
            if (chosen == null) return;
            if (!Engine.IsLarp(chosen) && Engine.IsLarp(Path.Combine(chosen, "Larp"))) chosen = Path.Combine(chosen, "Larp");
            if (!Engine.IsLarp(chosen)) throw new IOException("That folder does not contain a bundled LARP installation.");
            UseInstallation(chosen);
            if (page == "Editor") ReloadEditor();
        }

        private void UseInstallation(string folder)
        {
            if (!Engine.IsLarp(folder)) throw new IOException("The selected LARP installation is unavailable.");
            Directory.CreateDirectory(Path.GetDirectoryName(preferences));
            File.WriteAllText(preferences, folder);
            if (!installs.Contains(folder, StringComparer.OrdinalIgnoreCase)) installs.Add(folder);
            File.WriteAllLines(installationList, installs.Distinct(StringComparer.OrdinalIgnoreCase));
            larp = folder;
            UpdateSetup();
            ClearEditor();
            LoadInstallations();
        }

        private void LoadInstallations()
        {
            var rows = new[] { larp }.Concat(installs).Distinct(StringComparer.OrdinalIgnoreCase).Where(Engine.IsLarp)
                .Select(dir => new InstallationRow
                {
                    Folder = dir,
                    Label = ReleaseEngine.BuildBanner(dir).Replace("LarpCity ", "").Replace(" (FULL)", "").Replace(" (UPDATE)", "")
                }).ToList();
            foreach (var row in rows) if (String.IsNullOrWhiteSpace(row.Label)) row.Label = row.Folder;
            fillingInstallations = true;
            var picker = Get<ComboBox>("Installations");
            picker.ItemsSource = rows;
            picker.SelectedItem = rows.FirstOrDefault(r => r.Folder.Equals(larp, StringComparison.OrdinalIgnoreCase));
            fillingInstallations = false;
            Get<TextBlock>("ActivePath").Text = larp;
            Get<TextBlock>("ActivePath").ToolTip = larp;
            UpdateReleaseInfo();
        }

        private void SelectInstallation()
        {
            if (fillingInstallations || busy) return;
            var row = Get<ComboBox>("Installations").SelectedItem as InstallationRow;
            if (row == null || row.Folder.Equals(larp, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                UseInstallation(row.Folder);
                if (page == "Editor") ReloadEditor();
            }
            catch (Exception error) { Status(error.Message); }
        }

        private void ClearReleases()
        {
            Get<ListBox>("ReleaseList").ItemsSource = null;
            Get<TextBlock>("ReleaseEmpty").Visibility = Visibility.Visible;
            Get<TextBlock>("ReleaseEmpty").Text = "Check GitHub for available LarpCity builds.";
            UpdateReleaseInfo();
        }

        private async void CheckUpdates()
        {
            var channel = Get<ComboBox>("Edition").SelectedItem as ComboBoxItem;
            if (channel == null) return;
            string edition = (string)channel.Content;
            bool previews = Get<CheckBox>("Previews").IsChecked == true;
            List<Release> releases = null;
            await Run("Checking official LarpCity releases on GitHub…", () =>
            {
                releases = ReleaseEngine.Check(edition, previews);
                return releases.Any(r => ReleaseEngine.CanInstall(r, larp)) ?
                    "Official release available. Select it to install a verified copy." :
                    "No newer matching build found for the selected edition.";
            });
            if (releases == null) return;
            var list = Get<ListBox>("ReleaseList");
            list.ItemsSource = releases;
            list.SelectedItem = releases.FirstOrDefault(r => ReleaseEngine.CanInstall(r, larp)) ?? releases.FirstOrDefault();
            Get<TextBlock>("ReleaseEmpty").Visibility = releases.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("ReleaseEmpty").Text = "No verified Windows package found for this edition.";
            UpdateReleaseInfo();
        }

        private void UpdateReleaseInfo()
        {
            var release = Get<ListBox>("ReleaseList").SelectedItem as Release;
            bool canInstall = release != null && Engine.IsLarp(larp) && ReleaseEngine.CanInstall(release, larp);
            Get<Button>("InstallRelease").IsEnabled = canInstall;
            Get<TextBlock>("ReleaseTitle").Text = release == null ? "Side-by-side updates" : release.Title;
            Get<TextBlock>("UpdateSummary").Text = release == null ?
                "Your saves, settings, cache and mods are copied to the new build. You can switch back here." :
                !canInstall ? "This build is already installed or is older than the active build." :
                release.Preview ? "This is a test build. Your current installation remains available here." :
                "Installs in a new folder and copies your saves, settings, cache and mods.";
        }

        private async void InstallRelease()
        {
            var release = Get<ListBox>("ReleaseList").SelectedItem as Release;
            if (release == null || !ReleaseEngine.CanInstall(release, larp)) return;
            try
            {
                Engine.EnsureClosed();
                string source = larp;
                string destination = ReleaseEngine.SuggestedDestination(source, release);
                if (Dialog("Install " + release.Tag + "?", "Copy your current installation and apply the verified " +
                    (release.Preview ? "test build" : "stable build") + " in a new folder. Saves can progress independently after you switch.",
                    new TextBlock { Text = destination, TextWrapping = TextWrapping.Wrap, Foreground = MakeBrush("#506175") },
                    new[] { "Install build" }) != 1) return;
                bool installed = false;
                await Run("Preparing the LARP update…", () =>
                {
                    ReleaseEngine.Install(source, destination, release,
                        message => window.Dispatcher.BeginInvoke(new Action(() => Status(message))));
                    installed = true;
                    return "Installed " + release.Title + ".";
                });
                if (!installed) return;
                UseInstallation(destination);
                Status("Installed " + release.Title + ". Switch builds from LARP updates.");
            }
            catch (Exception error) { Status(error.Message); }
        }

        private async void Restore()
        {
            var row = Get<ListBox>("Backups").SelectedItem as BackupRow;
            if (row == null) return;
            try
            {
                Engine.EnsureClosed();
                if (Dialog("Restore this backup?", "Restore saves and storage from " + row.Name + ". The app backs up the current profile first.",
                    null, new[] { "Restore backup" }) != 1) return;
                string result = null;
                await Run("Restoring the selected backup…", () =>
                {
                    Engine.Restore(larp, row.Location);
                    result = "Backup restored. Open Story Mode → Load Game to choose your save.";
                    return result;
                });
                if (result != null) { ClearEditor(); LoadBackups(); Status(result); }
            }
            catch (Exception error) { Status(error.Message); }
        }

        private async void Snapshot()
        {
            await Run("Copying the current LARP profile…", () =>
            {
                Engine.Snapshot(larp);
                return "Profile backup created.";
            });
            LoadBackups();
        }

        private void LoadLog()
        {
            string path = Path.Combine(larp, "logs", "play.log");
            var preview = Get<TextBox>("LogPreview");
            if (!File.Exists(path))
            {
                preview.Text = "No play.log is available for this installation.";
                return;
            }
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                const int tail = 96 * 1024;
                bool clipped = stream.Length > tail;
                if (clipped) stream.Seek(-tail, SeekOrigin.End);
                using (var reader = new StreamReader(stream))
                {
                    if (clipped) reader.ReadLine();
                    preview.Text = reader.ReadToEnd();
                }
            }
            preview.ScrollToEnd();
        }

        private async void BundleLogs()
        {
            await Run("Bundling LARP diagnostics…", () =>
            {
                if (!Engine.IsLarp(larp)) throw new IOException("Choose a LARP installation first.");
                var start = new ProcessStartInfo(Path.Combine(larp, @"bin\larp.exe"), "zip-logs")
                {
                    WorkingDirectory = larp, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                start.EnvironmentVariables["LARP_DATA_DIR"] = Path.Combine(larp, "data");
                start.EnvironmentVariables["LARP_CACHE_DIR"] = Path.Combine(larp, "cache");
                using (var process = Process.Start(start))
                {
                    var stdout = process.StandardOutput.ReadToEndAsync();
                    var stderr = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(45000))
                    {
                        process.Kill();
                        throw new IOException("LARP took too long to create the log bundle.");
                    }
                    if (process.ExitCode != 0)
                        throw new IOException("LARP could not bundle its logs. " + stderr.Result.Trim());
                    string summary = stdout.Result.Split('\n').Select(line => line.Trim())
                        .LastOrDefault(line => line.StartsWith("Logs zipped", StringComparison.OrdinalIgnoreCase));
                    return summary ?? "Log bundle created in the LARP logs folder.";
                }
            });
        }

        private int Dialog(string title, string explanation, UIElement content, string[] choices)
        {
            int option = 0;
            var popup = new Window { Owner = window, Title = title, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 458, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Background = MakeBrush("#F6F7F9"), Foreground = MakeBrush("#192432"), FontFamily = window.FontFamily };
            var panel = new StackPanel { Margin = new Thickness(21) };
            panel.Children.Add(new TextBlock { Text = title, FontSize = 23, Foreground = popup.Foreground });
            panel.Children.Add(new TextBlock { Text = explanation, TextWrapping = TextWrapping.Wrap,
                Foreground = MakeBrush("#506175"), Margin = new Thickness(0, 9, 0, 12), FontSize = 14 });
            if (content != null) panel.Children.Add(content);
            var controls = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var labels = new[] { "Cancel" }.Concat(choices.Reverse()).ToArray();
            for (int i = 0; i < labels.Length; i++)
            {
                int selection = i == 0 ? 0 : labels.Length - i;
                var button = new Button { Content = labels[i], Margin = new Thickness(6, 0, 0, 0),
                    Style = (Style)window.Resources[selection == 1 ? "Primary" : "Button"],
                    IsCancel = selection == 0, IsDefault = selection == 1 };
                button.Click += (_, __) => { option = selection; popup.Close(); };
                controls.Children.Add(button);
            }
            panel.Children.Add(controls);
            popup.Content = panel;
            controllerDialog = popup;
            try { popup.ShowDialog(); }
            finally { controllerDialog = null; }
            return option;
        }

        private string ConfiguredGame()
        {
            string file = Path.Combine(larp, "game-dir.txt");
            string first = File.Exists(file) ? File.ReadLines(file).FirstOrDefault() : null;
            return first == null ? null : first.Trim();
        }

        private static Regex OptionLine(string key)
        {
            return new Regex(@"^([ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*)([^#;\r\n]*)([^\r\n]*)",
                RegexOptions.IgnoreCase | RegexOptions.Multiline);
        }

        private static string ReadOption(string settings, string key, string fallback)
        {
            var matches = OptionLine(key).Matches(settings);
            return matches.Count == 0 ? fallback : matches[matches.Count - 1].Groups[2].Value.Trim();
        }

        private static string SetOption(string settings, string key, string value)
        {
            Regex line = OptionLine(key);
            return line.IsMatch(settings) ? line.Replace(settings, m =>
                m.Groups[1].Value + value + Regex.Match(m.Groups[2].Value, "[ \t]*$").Value + m.Groups[3].Value) :
                (settings.Length == 0 || settings.EndsWith("\n") ? settings : settings + Environment.NewLine) +
                key + " = " + value + Environment.NewLine;
        }

        private void UpdateSetup()
        {
            bool ready = Engine.IsLarp(larp);
            string build = Path.Combine(larp, "BUILD.txt");
            string label = ready && File.Exists(build) ? File.ReadLines(build).FirstOrDefault() : null;
            Get<TextBlock>("Build").Text = ready ? (label ?? "LARP detected").Replace(" (FULL)", "").Replace(" (UPDATE)", "") : "LARP folder needed";
            Get<TextBlock>("Build").ToolTip = larp;
            string edition = ReleaseEngine.BuildEdition(label ?? "");
            string recommended = ReleaseEngine.EditionFor(gpu, edition);
            Get<TextBlock>("HardwareSummary").Text = gpu + (edition.Length == 0 ? "" : "  •  " + edition + " build") +
                (edition.Length > 0 && edition != recommended ? "  •  " + recommended + " build available under LARP updates" : "");
            string game = ConfiguredGame();
            bool hasGame = !String.IsNullOrWhiteSpace(game) && File.Exists(Path.Combine(game, "game_scarlett_master.exe"));
            Get<TextBlock>("GamePath").Text = hasGame ? Path.Combine(game, "game_scarlett_master.exe") :
                "Choose the folder with game_scarlett_master.exe.";
            Get<Button>("LaunchS").IsEnabled = ready && hasGame;
            Get<Button>("LaunchX").IsEnabled = ready && hasGame;
            Get<Button>("ConfigureGame").IsEnabled = ready;
            Get<Button>("SaveFps").IsEnabled = ready;
            Get<Button>("Snapshot").IsEnabled = ready;
            Get<Button>("ZipLogs").IsEnabled = ready;
            Get<Button>("Logs").IsEnabled = Directory.Exists(Path.Combine(larp, "logs"));
            string options = Path.Combine(larp, "options.ini");
            string contents = File.Exists(options) ? File.ReadAllText(options) : "";
            string value = ReadOption(contents, "frame_rate", "60");
            Get<ComboBox>("Fps").SelectedIndex = value == "30" ? 0 : value == "40" ? 1 : 2;
            Get<TextBox>("Budget").Text = ReadOption(contents, "stream_budget", "default");
            Get<TextBox>("Fsr").Text = ReadOption(contents, "fsr_fg_version", "default");
        }

        private static void WriteSetting(string path, string value)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, value, new UTF8Encoding(true));
                if (File.Exists(path))
                    File.Replace(temp, path, path + ".savestudio-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".bak");
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private void ConfigureGame()
        {
            Engine.EnsureClosed();
            string chosen = Folder("Choose the folder with game_scarlett_master.exe", ConfiguredGame() ?? Engine.GameRoot);
            if (chosen == null) return;
            if (!File.Exists(Path.Combine(chosen, "game_scarlett_master.exe")) &&
                File.Exists(Path.Combine(chosen, "game", "game_scarlett_master.exe"))) chosen = Path.Combine(chosen, "game");
            if (!File.Exists(Path.Combine(chosen, "game_scarlett_master.exe"))) throw new IOException("The selected folder has no game_scarlett_master.exe.");
            WriteSetting(Path.Combine(larp, "game-dir.txt"), chosen + Environment.NewLine);
            UpdateSetup();
            Status("Game folder saved.");
        }

        private void SaveFps()
        {
            Engine.EnsureClosed();
            string value = (string)((ComboBoxItem)Get<ComboBox>("Fps").SelectedItem).Tag;
            string budget = Get<TextBox>("Budget").Text.Trim().ToLowerInvariant();
            string fsr = Get<TextBox>("Fsr").Text.Trim().ToLowerInvariant();
            if (!Regex.IsMatch(budget, @"^(default|[1-9][0-9]{0,6})$"))
                throw new IOException("Streaming budget must be default or a number in MB.");
            if (!Regex.IsMatch(fsr, @"^(default|[0-9]+(\.[0-9]+){0,2})$"))
                throw new IOException("FSR generation version must be default or a version such as 3.1.");
            string file = Path.Combine(larp, "options.ini");
            string original = File.Exists(file) ? File.ReadAllText(file) : "";
            string next = SetOption(SetOption(SetOption(original, "frame_rate", value), "stream_budget", budget), "fsr_fg_version", fsr);
            if (next != original) WriteSetting(file, next);
            Status("Launch settings saved for the next start.");
        }

        private void Launch(string console)
        {
            Engine.EnsureClosed();
            if (!Directory.Exists(Engine.Profile(larp)) && Engine.Backups(larp).Count > 0)
                throw new IOException("The active profile is missing. Restore a backup before starting the game.");
            var start = new ProcessStartInfo(Path.Combine(larp, "series-" + console + ".cmd"))
            {
                WorkingDirectory = larp, UseShellExecute = true,
                Arguments = Get<CheckBox>("Intro").IsChecked == true ? "-Intro" : ""
            };
            using (Process.Start(start)) { }
            Status("Started the Series " + console.ToUpperInvariant() + " launcher.");
        }

        private static void Open(string location)
        {
            using (Process.Start(new ProcessStartInfo(location) { UseShellExecute = true })) { }
        }

        private static void OpenLocal(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) throw new IOException("This file or folder has not been created yet.");
            Open(path);
        }

#if STUDIO_VERIFY
        private void Capture(string path)
        {
            var visual = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var output = File.Create(path)) png.Save(output);
        }

#endif
    }
}

