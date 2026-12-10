using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SaveStudio
{
    internal sealed partial class Studio
    {
        private bool setupStarted;

        private void BindSetupTools()
        {
            Click("GetLarp", () =>
            {
                int choice = Dialog("Set up LarpCity",
                    "Choose an existing folder or download the official stable runtime for your GPU.",
                    null, new[] { "Download LarpCity", "Browse for LARP" });
                if (choice == 1) DownloadInitialLarp();
                if (choice == 2) ChooseLarpFromSetup();
            });
            Click("StablePreset", () =>
            {
                Get<ComboBox>("Fps").SelectedIndex = 0;
                Get<TextBox>("Budget").Text = "2500";
                Status("30 FPS and 2500 MB entered. Select Apply launch settings to save, then launch Series S.");
            });
            Click("ControllerHelp", () => Dialog("Controller controls",
                "Use an Xbox or XInput controller. D-pad or left stick moves focus. A selects. B closes launcher dialogs or returns to Settings. LB and RB switch pages. Menu opens Play. Use the keyboard for typing and Windows file pickers.",
                null, new[] { "OK" }));
        }

        private void ChooseLarpFromSetup()
        {
            try
            {
                ChooseLarp();
                if (Engine.IsLarp(larp)) ShowPage("Launch");
            }
            catch (Exception error) { Status(error.Message); }
        }

        private async void DownloadInitialLarp()
        {
            if (setupStarted || busy) return;
            setupStarted = true;
            ShowPage("Release");
            try
            {
                string edition = ReleaseEngine.EditionFor(gpu, "");
                string installed = null;
                await Run("Finding the official " + edition + " package…", () =>
                {
                    var release = ReleaseEngine.Check(edition, false).FirstOrDefault();
                    if (release == null) throw new IOException("No verified stable " + edition +
                        " package is available. Use Settings to select an existing installation.");
                    string home = Path.Combine(Engine.Settings, "runtimes");
                    Directory.CreateDirectory(home);
                    string folder = Path.Combine(home, release.Tag + "-" + edition.Replace(" ", "-").ToLowerInvariant());
                    string destination = Path.Combine(folder, "Larp");
                    if (!Engine.IsLarp(destination))
                    {
                        int suffix = 2;
                        while (Directory.Exists(folder) || File.Exists(folder))
                            folder = Path.Combine(home, release.Tag + "-" + edition.Replace(" ", "-").ToLowerInvariant() + "-" + suffix++);
                        destination = Path.Combine(folder, "Larp");
                        ReleaseEngine.Install(null, destination, release,
                            message => window.Dispatcher.BeginInvoke(new Action(() => Status(message))));
                    }
                    installed = destination;
                    return "LarpCity is ready.";
                });
                if (installed == null) return;
                UseInstallation(installed);
                ShowPage("Launch");
                Status("LarpCity is ready. Choose your game folder under Play.");
            }
            catch (Exception error) { Status(error.Message); }
            finally { setupStarted = false; }
        }
    }
}
