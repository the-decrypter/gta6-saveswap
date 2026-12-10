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
        private TextBox health;
        private CheckBox armour, attributes;
        private bool loadingSlots;

        private void BindEditor()
        {
            Click("RefreshSlots", ReloadEditor);
            Click("ForceRedecode", () => { if (!String.IsNullOrWhiteSpace(editorSource)) OpenEditorSource(editingSlot, editorSource, true); });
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
            activeReport = null;
            editingSlot = null;
            editorSource = fingerprint = null;
            moneyFields.Clear();
            completionFields.Clear();
            health = null;
            armour = attributes = null;
            Get<StackPanel>("EditFields").Children.Clear();
            Get<TextBlock>("EditorTitle").Text = "Select a story slot";
            Get<TextBlock>("EditorSummary").Text = "Choose an installed slot or open a decrypted save.";
            Get<TextBlock>("EditorHint").Text = "";
            Get<Button>("PreviewEdits").IsEnabled = Get<Button>("ApplyEdits").IsEnabled = Get<Button>("ForceRedecode").IsEnabled = false;
            Get<Border>("DecodeBadge").Visibility = Visibility.Collapsed;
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
                        foreach (var slot in slots)
                        {
                            string title = LocalDecoder.Title(Path.Combine(slot.Folder, "0"));
                            if (!String.IsNullOrWhiteSpace(title)) slot.Name = title;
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

        private string SelectedEditorLang()
        {
            var item = Get<ComboBox>("EditorLang").SelectedItem as ComboBoxItem;
            return item != null && item.Tag != null ? (string)item.Tag : "en";
        }

        private async void OpenEditorSource(Slot slot, string source, bool forceRefresh = false)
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
                    opened = LocalDecoder.Inspect(source, slot != null, SelectedEditorLang(), forceRefresh);
                    return SaveBridge.Text(opened, "decodeStatus");
                });
                if (opened == null) return;
                editingSlot = slot;
                editorSource = source;
                fingerprint = SaveBridge.Text(opened, "fingerprint");
                BuildFields(SaveBridge.Map(SaveBridge.Value(opened, "report")));
                string kind = SaveBridge.Text(opened, "decodeKind");
                var badge = Get<Border>("DecodeBadge");
                var badgeText = Get<TextBlock>("DecodeBadgeText");
                badgeText.Text = SaveBridge.Text(opened, "decodeStatus");
                badge.Background = MakeBrush(kind == "cached" ? "#E6F4EA" : kind == "changed" ? "#FEF7E0" : "#E8F0FE");
                badgeText.Foreground = MakeBrush(kind == "cached" ? "#137333" : kind == "changed" ? "#B06000" : "#165CA7");
                badge.Visibility = Visibility.Visible;
                Get<Button>("ApplyEdits").Content = slot == null ? "Export edited copy" : "Save to slot";
                Get<TextBlock>("EditorHint").Text = slot == null ? "Edits export to a new file." : "A profile backup is created before saving.";
                Get<Button>("PreviewEdits").IsEnabled = Get<Button>("ApplyEdits").IsEnabled = Get<Button>("ForceRedecode").IsEnabled = true;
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

            activeReport = report;
            extraChoices.Clear();
            profileFields.Clear();
            statDraft.Clear();
            var tabBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            panel.Children.Add(tabBar);
            var pages = new List<StackPanel>();
            var tabButtons = new List<Button>();
            Action<int> selectTab = idx =>
            {
                for (int i = 0; i < pages.Count; i++)
                {
                    pages[i].Visibility = i == idx ? Visibility.Visible : Visibility.Collapsed;
                    tabButtons[i].Style = (Style)window.Resources[i == idx ? "Primary" : "Button"];
                }
            };
            Action<string> category = title =>
            {
                int index = pages.Count;
                panel = new StackPanel { Visibility = Visibility.Collapsed };
                pages.Add(panel);
                Get<StackPanel>("EditFields").Children.Add(panel);
                var btn = new Button { Content = title, MinHeight = 30, Padding = new Thickness(11, 4, 11, 4), Margin = new Thickness(0, 0, 6, 6) };
                btn.Click += (_, __) => selectTab(index);
                tabButtons.Add(btn);
                tabBar.Children.Add(btn);
            };
            category("Overview");
            AddOverview(panel, report);
            category("Money");
            var maxButtons = new List<Action>();
            stacks = Toggle(panel, "Allow extra bank stacks (experimental)");
            ActionButton(panel, "All balances to max", () => maxButtons.ForEach(set => set()));
            var money = SaveBridge.Map(SaveBridge.Value(report, "money"));
            foreach (var row in SaveBridge.Rows(money, "items"))
            {
                string amount = SaveBridge.Text(row, "value"), kind = SaveBridge.Text(row, "kind"), owner = SaveBridge.Text(row, "owner");
                string label = kind == "bank" ? "Bank account" : kind == "savings" ? "Family Savings" :
                    owner == "jason" ? "Jason’s cash" : "Lucía’s cash";
                string limit = SaveBridge.Text(row, "max");
                var box = Input(panel, label, amount, "Maximum $" + limit);
                Action max = () => box.Text = stacks.IsChecked == true && SaveBridge.Value(row, "maxStacks") != null ? SaveBridge.Text(row,"maxStacks") : limit;
                maxButtons.Add(max);
                ActionButton(panel, "To max", max);
                moneyFields.Add(Tuple.Create(SaveBridge.Text(row, "id"), amount, box));
            }
            if (moneyFields.Count == 0)
                panel.Children.Add(new TextBlock { Text = "This save has no editable balances.", Foreground = MakeBrush("#506175") });

            category("Characters");
            var players = SaveBridge.Map(SaveBridge.Value(report,"players"));
            foreach (string who in new[] { "lucia", "jason" })
            {
                var player = SaveBridge.Map(SaveBridge.Value(players, who));
                if (player.ContainsKey("profile"))
                    profileFields[who] = Input(panel, who == "lucia" ? "Lucía’s criminal profile" : "Jason’s criminal profile", "", "Current " + SaveBridge.Text(player,"profile") + "  ·  −100 to 4");
            }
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

            category("Saved outfits");
            foreach (var character in SaveBridge.Rows(SaveBridge.Map(SaveBridge.Value(report,"outfits")), "characters"))
            {
                string who = SaveBridge.Text(character,"key");
                Section(panel, SaveBridge.Text(character,"name"));
                foreach (var outfit in SaveBridge.Rows(character,"outfits"))
                {
                    string state = SaveBridge.Text(outfit,"state");
                    var check = Toggle(panel, SaveBridge.Text(outfit,"name") + "  " + SaveBridge.Text(outfit,"variant").Replace('_',' '));
                    check.IsEnabled = state == "add" || state == "no_room";
                    check.ToolTip = state.Replace('_',' ');
                    extraChoices.Add(Tuple.Create(who + ".add", SaveBridge.Text(outfit,"id"), check));
                }
                foreach (var saved in SaveBridge.Rows(character,"slots").Where(r => Object.Equals(SaveBridge.Value(r,"removable"),true)))
                    extraChoices.Add(Tuple.Create(who + ".clear", SaveBridge.Text(saved,"slot"), Toggle(panel, "Remove outfit in slot " + SaveBridge.Text(saved,"number") + " (experimental)")));
            }
            category("Completion");
            var tested = new List<CheckBox>();
            ActionButton(panel, "Select tested parts", () => tested.ForEach(c => c.IsChecked = true));
            foreach (var row in SaveBridge.Rows(progress,"parts"))
            {
                string key = SaveBridge.Text(row,"key"), risk = SaveBridge.Text(row,"risk");
                var check = Toggle(panel, Char.ToUpperInvariant(key[0]) + key.Substring(1) + "  ·  " + risk);
                check.IsEnabled = Object.Equals(SaveBridge.Value(row,"available"),true);
                if (check.IsEnabled && risk == "tested") tested.Add(check);
                completionFields.Add(Tuple.Create(key,check));
            }
            category("Cheat unlocks");
            earlyCheats = Toggle(panel, "Allow cheats before the story ending (experimental)");
            ActionButton(panel, "Select all available", () => extraChoices.Where(c => c.Item1 == "cheats" && c.Item3.IsEnabled).ToList().ForEach(c => c.Item3.IsChecked = true));
            foreach (var row in SaveBridge.Rows(SaveBridge.Map(SaveBridge.Value(report,"cheats")), "entries"))
            {
                bool unlocked = Object.Equals(SaveBridge.Value(row,"unlocked"),true);
                var check = Toggle(panel, SaveBridge.Text(row,"name") + (unlocked ? "  ·  Unlocked" : ""));
                check.IsEnabled = !unlocked;
                extraChoices.Add(Tuple.Create("cheats", SaveBridge.Text(row,"id"),check));
            }
            category("Raw stats");
            AddStats(panel, report);
            selectTab(0);
        }

        private static void Section(StackPanel panel, string name)
        {
            panel.Children.Add(new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 8) });
        }

        private static CheckBox Toggle(StackPanel panel, string label)
        {
            var check = new CheckBox { Content = label, Foreground = MakeBrush("#192432"), Margin = new Thickness(0, 0, 0, 8) };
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
            description.Children.Add(new TextBlock { Text = note, Foreground = MakeBrush("#506175"), FontSize = 11, Margin = new Thickness(0, 3, 0, 0) });
            var box = new TextBox { Text = text, Padding = new Thickness(7, 5, 7, 5), VerticalAlignment = VerticalAlignment.Center,
                Foreground = MakeBrush("#192432"), Background = MakeBrush("#FFFFFF"), BorderBrush = MakeBrush("#BEC8D2") };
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
            var profiles = new Dictionary<string, object>();
            foreach (var field in profileFields.Where(f => f.Value.Text.Trim().Length != 0))
            {
                decimal parsed;
                if (!Decimal.TryParse(field.Value.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) || parsed < -100m || parsed > 4m)
                    throw new IOException("Enter criminal profile values between -100 and 4.");
                profiles[field.Key] = parsed;
            }
            if (profiles.Count != 0) { characters["profiles"] = profiles; plan["character"] = characters; }
            if (money.Count != 0 && stacks.IsChecked == true) plan["moneyStacks"] = true;
            var chosen = extraChoices.Where(c => c.Item3.IsChecked == true).ToList();
            var outfits = new Dictionary<string,object>();
            foreach (var who in new[] { "lucia", "jason" })
            {
                var spec = new Dictionary<string,object>();
                foreach (var op in new[] { "add", "clear" })
                {
                    var ids = chosen.Where(c => c.Item1 == who + "." + op).Select(c => c.Item2).ToArray();
                    if (ids.Length > 0) spec[op] = ids;
                }
                if (spec.Count > 0) outfits[who] = spec;
            }
            if (outfits.Count != 0) plan["outfits"] = outfits;
            var cheats = chosen.Where(c => c.Item1 == "cheats").Select(c => c.Item2).ToArray();
            if (cheats.Length > 0) plan["cheats"] = cheats;
            if (earlyCheats.IsChecked == true) { if (cheats.Length == 0) throw new IOException("Select a cheat to enable before the ending."); plan["allowBeforeEnding"] = true; }
            var parts = completionFields.Where(c => c.Item2.IsChecked == true).Select(c => c.Item1).ToArray();
            if (parts.Length != 0) plan["completion"] = new { parts };
            if (advanced.IsChecked == true && statDraft.Count != 0)
            {
                plan["advanced"] = true;
                plan["stats"] = statDraft.Select(f => new { key = f.Key, value = f.Value }).ToArray();
            }
            if (plan.Count == 0) throw new IOException("Choose a value or checklist item to edit.");
            return plan;
        }

        private async void ReviewEdits(bool install, Dictionary<string, object> preset = null)
        {
            if (String.IsNullOrWhiteSpace(editorSource)) return;
            try
            {
                var plan = preset ?? BuildPlan();
                string source = editorSource, hash = fingerprint;
                Slot slot = editingSlot;
                if (install && slot != null) Engine.EnsureClosed();
                Dictionary<string, object> review = null;
                await Run("Checking your edits…", () =>
                {
                    review = SaveBridge.Call("preview", "source", source, "larp", slot != null, "keys", SaveBridge.FormatFile,
                        "fingerprint", hash, "plan", plan, "lang", SelectedEditorLang());
                    return "Edit preview is ready.";
                });
                if (review == null) return;
                var lines = SaveBridge.Rows(review, "changes").Select(row =>
                    SaveBridge.Text(row, "label") + "   " + SaveBridge.Text(row, "from") + " → " + SaveBridge.Text(row, "to")).ToList();
                if (lines.Count == 0) { Status("The selected edits did not change this save."); return; }
                var changes = new TextBox { Text = String.Join(Environment.NewLine, lines), TextWrapping = TextWrapping.Wrap,
                    IsReadOnly = true, MaxHeight = 225, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Background = MakeBrush("#FFFFFF"), Foreground = MakeBrush("#192432"), Padding = new Thickness(8) };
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
                            "fingerprint", hash, "plan", plan, "output", destination, "lang", SelectedEditorLang());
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
