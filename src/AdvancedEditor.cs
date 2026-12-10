using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SaveStudio
{
    internal sealed partial class Studio
    {
        private CheckBox earlyCheats, stacks, advanced;
        private readonly List<Tuple<string,string,CheckBox>> extraChoices = new List<Tuple<string,string,CheckBox>>();
        private readonly Dictionary<string,TextBox> profileFields = new Dictionary<string,TextBox>();
        private readonly Dictionary<string,object> statDraft = new Dictionary<string,object>();

        private static void ActionButton(StackPanel panel, string name, Action action)
        {
            var b = new Button { Content = name, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,2,0,8) };
            b.Click += (_, __) => action();
            panel.Children.Add(b);
        }

        private static void AddOverview(StackPanel panel, Dictionary<string,object> report)
        {
            foreach (string section in new[] { "world", "levels", "capacities", "players", "stats", "cheats" })
            {
                var fields = SaveBridge.Map(SaveBridge.Value(report,section));
                Section(panel, Char.ToUpperInvariant(section[0]) + section.Substring(1));
                foreach (var field in fields.Where(f => f.Key != "entries"))
                    ShowDetail(panel, field.Key, field.Value, 0);
            }
            ShowDetail(panel,"Bytes",SaveBridge.Value(report,"bytes"),0);
            ShowDetail(panel,"SHA-256",SaveBridge.Value(report,"sha256"),0);
        }

        private static void ShowDetail(StackPanel panel, string key, object value, int depth)
        {
            var map = value as Dictionary<string,object>;
            var items = value as object[];
            if (map != null || items != null)
            {
                var details = new StackPanel();
                panel.Children.Add(new Expander { Header = key, Content = details, Margin = new Thickness(6,2,0,3) });
                if (map != null) foreach (var f in map) ShowDetail(details,f.Key,f.Value,depth+1);
                if (items != null) for(int i=0;i<items.Length;i++) ShowDetail(details,(i+1).ToString(),items[i],depth+1);
            }
            else panel.Children.Add(new TextBlock { Text = key + "   " + Convert.ToString(value,CultureInfo.InvariantCulture),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8,3,0,4) });
        }

        private sealed class StatRow
        {
            public string Name, Key, Kind, Value;
            public override string ToString() { return Name + "   ·   " + Value; }
        }

        private void AddStats(StackPanel panel, Dictionary<string,object> report)
        {
            var rows = SaveBridge.Rows(report,"statTable").Select(r => new StatRow {
                Name = SaveBridge.Text(r,"label") + "   ·   " + SaveBridge.Text(r,"owner"),
                Key = SaveBridge.Text(r,"key"), Kind = SaveBridge.Text(r,"type"), Value = SaveBridge.Text(r,"value")
            }).ToList();
            var search = Input(panel,"Find a stat","","Search by name, owner or key");
            var list = new ListBox { Height = 180, ItemsSource = rows };
            panel.Children.Add(list);
            advanced = Toggle(panel,"Advanced · edit raw stats");
            var value = Input(panel,"New value","","Select a stat first");
            value.IsEnabled = false;
            advanced.Click += (_, __) => value.IsEnabled = advanced.IsChecked == true;
            search.TextChanged += (_, __) => list.ItemsSource = rows.Where(r => (r.Name + " " + r.Key).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            list.SelectionChanged += (_, __) => {
                var row = list.SelectedItem as StatRow;
                value.Text = row == null ? "" : statDraft.ContainsKey(row.Key) ? Convert.ToString(statDraft[row.Key],CultureInfo.InvariantCulture) : row.Value;
            };
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
            ActionButton(panel,"Stage stat change",() => {
                var row = list.SelectedItem as StatRow;
                if (row == null || advanced.IsChecked != true) { note.Text = "Select a stat and enable advanced editing."; return; }
                try
                {
                    object next;
                    string raw = value.Text.Trim();
                    if (row.Kind == "bool") next = (raw == "1") ? true : (raw == "0") ? false : Boolean.Parse(raw);
                    else if (row.Kind == "float") next = Double.Parse(raw, CultureInfo.InvariantCulture);
                    else next = Int64.Parse(raw, CultureInfo.InvariantCulture);
                    statDraft[row.Key] = next;
                    note.Text = statDraft.Count + " staged. Preview edits to review.";
                }
                catch (Exception e) { note.Text = e.Message; }
            });
            ActionButton(panel, "Unstage selected", () => {
                var row = list.SelectedItem as StatRow;
                if (row != null && statDraft.Remove(row.Key))
                    note.Text = statDraft.Count + " staged.";
            });
            ActionButton(panel, "Clear all staged", () => {
                statDraft.Clear();
                note.Text = "All staged raw stat edits cleared.";
            });
            panel.Children.Add(note);
        }
    }
}
