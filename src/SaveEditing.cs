using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace SaveStudio
{
    internal static class SaveBridge
    {
        public static readonly string FormatFile = Path.Combine(Engine.Settings, "xbox-format.txt");
        private const string FormatUrl = "https://raw.githubusercontent.com/alfizari/GTA-6-Save-decrypt/ea3b8f4/gta6_save_tool.py";
        private const string FormatHash = "C3D68AB1112B276D2BB91CEAB80AD757E29E5216860B111B9E23ED3574605BE4";
        private static readonly string Bundle = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine");

        public static Dictionary<string, object> Call(string method, params object[] arguments)
        {
            string interpreter = Path.Combine(Bundle, "python", "python.exe");
            string bridge = Path.Combine(Bundle, "editor_bridge.py");
            if (!File.Exists(interpreter) || !File.Exists(bridge))
                throw new IOException("Extract the complete LARP Control package before opening the Save Editor.");
            var request = new Dictionary<string, object> { { "method", method } };
            for (int i = 0; i < arguments.Length; i += 2) request.Add((string)arguments[i], arguments[i + 1]);
            var json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            var start = new ProcessStartInfo(interpreter, "-I -B \"" + bridge + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Bundle,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            start.EnvironmentVariables.Remove("SAVE_LAB_ENGINE");
            using (var process = Process.Start(start))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                string message = json.Serialize(request);
                // Write UTF-8 without a byte-order mark, independently of the Windows console code page.
                byte[] payload = new UTF8Encoding(false).GetBytes(message + "\n");
                process.StandardInput.BaseStream.Write(payload, 0, payload.Length);
                process.StandardInput.Close();
                if (!process.WaitForExit(60000))
                {
                    process.Kill();
                    throw new IOException("The save engine did not finish within one minute.");
                }
                if (process.ExitCode != 0)
                    throw new IOException("The save engine could not finish. " + errors.Result.Split('\n').LastOrDefault(s => !String.IsNullOrWhiteSpace(s)));
                var response = Map(json.DeserializeObject(output.Result));
                if (response.ContainsKey("error")) throw new IOException(Text(response, "error"));
                return Map(Value(response, "result"));
            }
        }

        public static void SetFormat(string localFile)
        {
            Directory.CreateDirectory(Engine.Settings);
            string stage = Path.Combine(Engine.Settings, "format-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                if (localFile != null)
                {
                    if (new FileInfo(localFile).Length > 256 * 1024)
                        throw new IOException("The selected format file is too large.");
                    File.Copy(localFile, stage);
                }
                else
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    var request = (HttpWebRequest)WebRequest.Create(FormatUrl);
                    request.UserAgent = "LARP-Control/3.0";
                    request.AllowAutoRedirect = false;
                    request.Timeout = 15000;
                    request.ReadWriteTimeout = 15000;
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var input = response.GetResponseStream())
                    using (var writer = File.Create(stage))
                    {
                        byte[] buffer = new byte[4096];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            if (writer.Length + read > 256 * 1024) throw new IOException("The format download is too large.");
                            writer.Write(buffer, 0, read);
                        }
                    }
                    if (ReleaseEngine.Hash(stage) != FormatHash)
                        throw new IOException("The downloaded format file did not match its published checksum.");
                }
                Call("keys", "keys", stage);
                if (File.Exists(FormatFile)) File.Replace(stage, FormatFile, null);
                else File.Move(stage, FormatFile);
            }
            finally { if (File.Exists(stage)) File.Delete(stage); }
        }

        public static Dictionary<string, object> Map(object value)
        {
            return value as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        public static object Value(Dictionary<string, object> row, string key)
        {
            object value;
            return row.TryGetValue(key, out value) ? value : null;
        }

        public static string Text(Dictionary<string, object> row, string key)
        {
            return Convert.ToString(Value(row, key), CultureInfo.InvariantCulture);
        }

        public static IEnumerable<Dictionary<string, object>> Rows(Dictionary<string, object> row, string key)
        {
            return (Value(row, key) as object[] ?? new object[0]).Select(Map);
        }
    }

    internal sealed partial class Studio
    {
        private Slot editingSlot;
        private string editorSource, fingerprint;
        private readonly List<Tuple<string, string, TextBox>> moneyFields = new List<Tuple<string, string, TextBox>>();
        private readonly List<Tuple<string, CheckBox>> completionFields = new List<Tuple<string, CheckBox>>();
        private readonly List<Tuple<string, ComboBox>> outfitFields = new List<Tuple<string, ComboBox>>();
        private ComboBox cheatChoice;
        private TextBox health;
        private CheckBox armour, attributes;
        private bool loadingSlots;

        private void BindEditor()
        {
            Click("RefreshSlots", ReloadEditor);
            Click("OpenJsav", OpenJsav);
            Click("SetupKeys", SetupKeys);
            Click("PreviewEdits", () => ReviewEdits(false));
            Click("ApplyEdits", () => ReviewEdits(true));
            Get<ListBox>("Slots").SelectionChanged += (_, __) =>
            {
                var slot = Get<ListBox>("Slots").SelectedItem as Slot;
                if (!loadingSlots && !busy && slot != null) OpenEditorSource(slot, slot.Folder);
            };
            ClearEditor();
        }

        private void ClearEditor()
        {
            editingSlot = null;
            editorSource = fingerprint = null;
            moneyFields.Clear();
            completionFields.Clear();
            outfitFields.Clear();
            health = null;
            armour = attributes = null;
            cheatChoice = null;
            Get<StackPanel>("EditFields").Children.Clear();
            Get<TextBlock>("EditorTitle").Text = "Select a story slot";
            Get<TextBlock>("EditorSummary").Text = "Choose an installed slot or open a decrypted save.";
            Get<TextBlock>("EditorHint").Text = "";
            Get<Button>("PreviewEdits").IsEnabled = Get<Button>("ApplyEdits").IsEnabled = false;
            Get<Button>("SetupKeys").Content = File.Exists(SaveBridge.FormatFile) ? "Xbox format ready" : "Set up Xbox format";
        }

        private async void ReloadEditor()
        {
            try
            {
                var slots = Engine.ListSlots(larp);
                string previous = editingSlot == null ? null : editingSlot.Container;
                ClearEditor();
                if (slots.Count > 0)
                {
                    await Run("Reading story slot names…", () =>
                    {
                        var names = SaveBridge.Call("list", "slots", slots.Select(slot => new
                        {
                            id = slot.Container, source = Path.Combine(slot.Folder, "0")
                        }).ToArray());
                        foreach (var row in SaveBridge.Rows(names, "slots"))
                        {
                            var match = slots.FirstOrDefault(slot => slot.Container == SaveBridge.Text(row, "id"));
                            if (match != null) match.Name = SaveBridge.Text(row, "name");
                        }
                        return slots.Count + (slots.Count == 1 ? " story slot found." : " story slots found.");
                    });
                }
                var list = Get<ListBox>("Slots");
                loadingSlots = true;
                list.ItemsSource = slots;
                loadingSlots = false;
                Get<TextBlock>("NoSlots").Visibility = slots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                list.SelectedItem = slots.FirstOrDefault(slot => slot.Container == previous) ??
                    slots.FirstOrDefault(slot => slot.Title != "SARC0015") ?? slots.FirstOrDefault();
            }
            catch (Exception error) { Status(error.Message); }
        }

        private void OpenJsav()
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open a decrypted GTA VI story save",
                Filter = "Game saves (*.jsav;*.dat)|*.jsav;*.dat|All files (*.*)|*.*"
            };
            if (picker.ShowDialog(window) != true) return;
            Get<ListBox>("Slots").SelectedItem = null;
            OpenEditorSource(null, picker.FileName);
        }

        private async void SetupKeys()
        {
            try
            {
                int choice = Dialog("Xbox format setup", "LARP slots need the Xbox format file. Fetch the verified reference file or choose a local copy. LARP Control reads it as text.",
                    null, new[] { "Fetch format file", "Choose local file" });
                if (choice == 0) return;
                string path = null;
                if (choice == 2)
                {
                    var picker = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = "Select a Save Garage key JSON or gta6_save_tool.py",
                        Filter = "Xbox format files (*.json;*.py;*.txt)|*.json;*.py;*.txt"
                    };
                    if (picker.ShowDialog(window) != true) return;
                    path = picker.FileName;
                }
                bool ready = false;
                await Run("Checking the Xbox format file…", () =>
                {
                    SaveBridge.SetFormat(path);
                    ready = true;
                    return "Xbox format is ready.";
                });
                if (!ready) return;
                Get<Button>("SetupKeys").Content = "Xbox format ready";
                var slot = Get<ListBox>("Slots").SelectedItem as Slot;
                if (slot != null) OpenEditorSource(slot, slot.Folder);
            }
            catch (Exception error) { Status(error.Message); }
        }

        private async void OpenEditorSource(Slot slot, string source)
        {
            try
            {
                ClearEditor();
                Get<TextBlock>("EditorTitle").Text = slot == null ? Path.GetFileName(source) : slot.Display;
                if (slot != null && !File.Exists(SaveBridge.FormatFile))
                {
                    Get<TextBlock>("EditorSummary").Text = "Set up the Xbox format file to open this slot.";
                    return;
                }
                Dictionary<string, object> opened = null;
                await Run("Reading the story save…", () =>
                {
                    opened = SaveBridge.Call("inspect", "source", source, "larp", slot != null, "keys", SaveBridge.FormatFile);
                    return "Save opened. Choose what you want to change.";
                });
                if (opened == null) return;
                editingSlot = slot;
                editorSource = source;
                fingerprint = SaveBridge.Text(opened, "fingerprint");
                BuildFields(SaveBridge.Map(SaveBridge.Value(opened, "report")));
                Get<Button>("ApplyEdits").Content = slot == null ? "Export edited copy" : "Save to slot";
                Get<TextBlock>("EditorHint").Text = slot == null ? "Edits export to a new file." : "A profile backup is created before saving.";
                Get<Button>("PreviewEdits").IsEnabled = Get<Button>("ApplyEdits").IsEnabled = true;
            }
            catch (Exception error) { Status(error.Message); }
        }

        private void BuildFields(Dictionary<string, object> report)
        {
            var panel = Get<StackPanel>("EditFields");
            var progress = SaveBridge.Map(SaveBridge.Value(report, "completion"));
            double percent;
            var progressValue = SaveBridge.Value(progress, "now");
            string summary = editingSlot == null ? "Decrypted story save" : editingSlot.Details + "  ·  LARP story slot";
            if (progressValue != null && Double.TryParse(Convert.ToString(progressValue, CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out percent))
                summary += "  ·  " + percent.ToString("0.0") + "% completion";
            Get<TextBlock>("EditorSummary").Text = summary;

            Section(panel, "Money");
            var money = SaveBridge.Map(SaveBridge.Value(report, "money"));
            foreach (var row in SaveBridge.Rows(money, "items"))
            {
                string amount = SaveBridge.Text(row, "value"), kind = SaveBridge.Text(row, "kind"), owner = SaveBridge.Text(row, "owner");
                string label = kind == "bank" ? "Bank account" : kind == "savings" ? "Family Savings" :
                    owner == "jason" ? "Jason’s cash" : "Lucía’s cash";
                string limit = SaveBridge.Text(row, "max");
                var box = Input(panel, label, amount, "Maximum $" + limit);
                moneyFields.Add(Tuple.Create(SaveBridge.Text(row, "id"), amount, box));
            }
            if (moneyFields.Count == 0)
                panel.Children.Add(new TextBlock { Text = "This save has no editable balances.", Foreground = MakeBrush("#A6B5C3") });

            Section(panel, "Characters");
            var world = SaveBridge.Map(SaveBridge.Value(report, "world"));
            var capacities = SaveBridge.Map(SaveBridge.Value(report, "capacities"));
            if (!Object.Equals(SaveBridge.Value(world, "available"), false))
            {
                string max = SaveBridge.Text(SaveBridge.Map(SaveBridge.Value(report, "limits")), "healthMax");
                health = Input(panel, "Set health", "", "Optional · 1–" + max);
                armour = Toggle(panel, "Fill armour");
            }
            if (!Object.Equals(SaveBridge.Value(capacities, "available"), false))
                attributes = Toggle(panel, "Max character capacities and attributes");

            foreach (var character in SaveBridge.Rows(SaveBridge.Map(SaveBridge.Value(report, "outfits")), "characters"))
            {
                var outfits = SaveBridge.Rows(character, "outfits").Where(row => SaveBridge.Text(row, "state") == "add").ToList();
                if (outfits.Count == 0) continue;
                if (outfitFields.Count == 0) Section(panel, "Saved outfits");
                var choice = new ComboBox { MinHeight = 32, Margin = new Thickness(0, 0, 10, 8) };
                choice.Items.Add(new ComboBoxItem { Content = SaveBridge.Text(character, "name") + " · Keep current outfits" });
                foreach (var row in outfits)
                {
                    string variant = SaveBridge.Text(row, "variant");
                    choice.Items.Add(new ComboBoxItem { Tag = SaveBridge.Text(row, "id"), Content =
                        SaveBridge.Text(row, "name") + (String.IsNullOrWhiteSpace(variant) ? "" : " · " + variant.Replace('_', ' ')) });
                }
                choice.SelectedIndex = 0;
                panel.Children.Add(choice);
                outfitFields.Add(Tuple.Create(SaveBridge.Text(character, "key"), choice));
            }

            var available = SaveBridge.Rows(progress, "parts").Where(row =>
                Object.Equals(SaveBridge.Value(row, "available"), true) && SaveBridge.Text(row, "risk") == "tested").ToList();
            if (available.Count > 0)
            {
                Section(panel, "Completion");
                foreach (var row in available)
                {
                    string key = SaveBridge.Text(row, "key");
                    string label = key == "gyms" ? "Gym memberships" : key == "activities" ? "Meditation spots" :
                        key == "fencing" ? "Fencing checklist" : key == "discovery" ? "Map discoveries" : key;
                    completionFields.Add(Tuple.Create(key, Toggle(panel, label)));
                }
            }

            var cheats = SaveBridge.Map(SaveBridge.Value(report, "cheats"));
            var availableCheats = SaveBridge.Rows(cheats, "entries").Where(c =>
                Object.Equals(SaveBridge.Value(c, "unlocked"), false) && !String.IsNullOrWhiteSpace(SaveBridge.Text(c, "name"))).ToList();
            if (availableCheats.Count > 0)
            {
                Section(panel, "Cheat unlocks · Experimental");
                cheatChoice = new ComboBox { MinHeight = 32, Margin = new Thickness(0, 0, 10, 8) };
                cheatChoice.Items.Add(new ComboBoxItem { Content = "Leave unlocks as they are" });
                foreach (var cheat in availableCheats) cheatChoice.Items.Add(new ComboBoxItem
                { Content = SaveBridge.Text(cheat, "name"), Tag = SaveBridge.Text(cheat, "id") });
                cheatChoice.SelectedIndex = 0;
                panel.Children.Add(cheatChoice);
            }
        }

        private static void Section(StackPanel panel, string name)
        {
            panel.Children.Add(new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 8) });
        }

        private static CheckBox Toggle(StackPanel panel, string label)
        {
            var check = new CheckBox { Content = label, Foreground = MakeBrush("#EFF6F7"), Margin = new Thickness(0, 0, 0, 8) };
            panel.Children.Add(check);
            return check;
        }

        private static TextBox Input(StackPanel panel, string label, string text, string note)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 10, 7) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
            var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            description.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
            description.Children.Add(new TextBlock { Text = note, Foreground = MakeBrush("#A6B5C3"), FontSize = 11, Margin = new Thickness(0, 3, 0, 0) });
            var box = new TextBox { Text = text, Padding = new Thickness(7, 5, 7, 5), VerticalAlignment = VerticalAlignment.Center,
                Foreground = MakeBrush("#EFF6F7"), Background = MakeBrush("#111A24"), BorderBrush = MakeBrush("#435565") };
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            Grid.SetColumn(box, 1);
            grid.Children.Add(description);
            grid.Children.Add(box);
            panel.Children.Add(grid);
            return box;
        }

        private Dictionary<string, object> BuildPlan()
        {
            var plan = new Dictionary<string, object>();
            var money = new List<object>();
            foreach (var entry in moneyFields)
            {
                if (entry.Item3.Text.Trim() == entry.Item2) continue;
                long value;
                if (!Int64.TryParse(entry.Item3.Text.Trim(), NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value) || value < 0)
                    throw new IOException("Enter money amounts as whole, non-negative dollars.");
                money.Add(new { id = entry.Item1, value = value });
            }
            if (money.Count != 0) plan["money"] = money;
            var characters = new Dictionary<string, object>();
            if (armour != null && armour.IsChecked == true) characters["fullArmour"] = true;
            if (attributes != null && attributes.IsChecked == true) characters["maxAttributes"] = true;
            if (health != null && health.Text.Trim().Length > 0)
            {
                int value;
                if (!Int32.TryParse(health.Text.Trim(), out value) || value < 1) throw new IOException("Enter a positive whole number for health.");
                characters["health"] = value;
            }
            if (characters.Count > 0) plan["character"] = characters;
            var outfits = new Dictionary<string, object>();
            foreach (var entry in outfitFields)
            {
                var item = entry.Item2.SelectedItem as ComboBoxItem;
                if (item != null && item.Tag != null) outfits[entry.Item1] = new { add = new[] { (string)item.Tag } };
            }
            if (outfits.Count > 0) plan["outfits"] = outfits;
            var parts = completionFields.Where(entry => entry.Item2.IsChecked == true).Select(entry => entry.Item1).ToArray();
            if (parts.Length > 0) plan["completion"] = new { parts };
            var cheat = cheatChoice == null ? null : cheatChoice.SelectedItem as ComboBoxItem;
            if (cheat != null && cheat.Tag != null) plan["cheats"] = new[] { (string)cheat.Tag };
            if (plan.Count == 0) throw new IOException("Choose a value or checklist item to edit.");
            return plan;
        }

        private async void ReviewEdits(bool install)
        {
            if (String.IsNullOrWhiteSpace(editorSource)) return;
            try
            {
                var plan = BuildPlan();
                string source = editorSource, hash = fingerprint;
                Slot slot = editingSlot;
                if (install && slot != null) Engine.EnsureClosed();
                Dictionary<string, object> review = null;
                await Run("Checking your edits…", () =>
                {
                    review = SaveBridge.Call("preview", "source", source, "larp", slot != null, "keys", SaveBridge.FormatFile,
                        "fingerprint", hash, "plan", plan);
                    return "Edit preview is ready.";
                });
                if (review == null) return;
                var lines = SaveBridge.Rows(review, "changes").Select(row =>
                    SaveBridge.Text(row, "label") + "   " + SaveBridge.Text(row, "from") + " → " + SaveBridge.Text(row, "to")).ToList();
                if (lines.Count == 0) { Status("The selected edits did not change this save."); return; }
                var changes = new TextBox { Text = String.Join(Environment.NewLine, lines), TextWrapping = TextWrapping.Wrap,
                    IsReadOnly = true, MaxHeight = 225, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Background = MakeBrush("#111A24"), Foreground = MakeBrush("#EFF6F7"), Padding = new Thickness(8) };
                if (Dialog("Review save changes", slot == null ? "The original file stays available." : "The launcher backs up your profile before replacing the selected slot.",
                    changes, new[] { install ? (slot == null ? "Export copy" : "Apply to slot") : "Done" }) != 1 || !install) return;
                string destination;
                if (slot == null)
                {
                    var picker = new Microsoft.Win32.SaveFileDialog { Title = "Save an edited copy",
                        FileName = Path.GetFileNameWithoutExtension(source) + "-edited.jsav", Filter = "Decrypted story save (*.jsav)|*.jsav" };
                    if (picker.ShowDialog(window) != true) return;
                    destination = picker.FileName;
                    if (File.Exists(destination)) throw new IOException("Choose a new output file to protect the existing copy.");
                }
                else destination = Path.Combine(Engine.Settings, "edit-" + Guid.NewGuid().ToString("N"));
                bool done = false;
                await Run("Writing and verifying the edited save…", () =>
                {
                    try
                    {
                        Directory.CreateDirectory(Engine.Settings);
                        SaveBridge.Call("write", "source", source, "larp", slot != null, "keys", SaveBridge.FormatFile,
                            "fingerprint", hash, "plan", plan, "output", destination);
                        if (slot != null) Engine.InstallEdit(larp, slot, destination, hash);
                        done = true;
                        return slot == null ? "Edited copy saved to " + destination : "Edited slot saved. The previous profile is in Backups.";
                    }
                    finally
                    {
                        if (slot != null && Directory.Exists(destination)) Directory.Delete(destination, true);
                    }
                });
                if (done && slot != null)
                {
                    OpenEditorSource(slot, source);
                    LoadBackups();
                }
            }
            catch (Exception error) { Status(error.Message); }
        }
    }
}
