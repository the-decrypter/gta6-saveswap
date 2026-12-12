using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SaveStudio
{
    internal sealed partial class Studio
    {
        private const string PortWatchSite = "https://portwatch-vi.xyz/";
        private bool watchingPorts;

        private void BindRuntimeDashboard()
        {
            Click("DashboardRail", () => ShowPage("Dashboard"));
            Click("WatchRail", () => ShowPage("Watch"));
            Click("DashboardLarp", () => ShowPage("Launch"));
            Click("DashboardVodka", () => ShowPage("Vodka"));
            Click("DashboardBenchmark", BenchmarkMachine);
            Click("WatchRefresh", RefreshPortWatch);
            Click("WatchSite", () => Open(PortWatchSite));
            Click("SaveGarageOfficial", () => Open("https://github.com/NotHGM/save-garage/releases/latest"));
            Click("SaveGarageXbox", () => Open("https://github.com/NotHGM/save-garage#back-to-an-xbox"));
            ShowPage("Dashboard");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
            timer.Tick += (_, __) => RefreshPortWatch();
            window.ContentRendered += (_, __) => { timer.Start(); RefreshPortWatch(); };
            window.Closed += (_, __) => timer.Stop();
        }

        private async void BenchmarkMachine()
        {
            await Run("Measuring CPU throughput and RAM copy speed…", () =>
            {
                int threads = Math.Max(1, Math.Min(Environment.ProcessorCount, 32));
                var data = new byte[8 * 1024 * 1024];
                var buffer = new byte[64 * 1024 * 1024];
                var target = new byte[buffer.Length];
                buffer[buffer.Length - 1] = 1;
                using (var hash = SHA256.Create()) hash.ComputeHash(data);
                var timer = Stopwatch.StartNew();
                Parallel.For(0, threads, worker =>
                {
                    using (var hash = SHA256.Create())
                        for (int block = 0; block < 8; block++) hash.ComputeHash(data);
                });
                double sha = (8d * 8 * threads) / timer.Elapsed.TotalSeconds;
                Buffer.BlockCopy(buffer, 0, target, 0, buffer.Length);
                timer.Restart();
                for (int copy = 0; copy < 64; copy++) Buffer.BlockCopy(buffer, 0, target, 0, buffer.Length);
                double bandwidth = 4 / timer.Elapsed.TotalSeconds;
                double weighted = Math.Sqrt(Math.Min(sha / 16000, 1) * Math.Min(bandwidth / 65, 1));
                int score = Math.Max(1, (int)Math.Round(weighted * 10000000));
                string advice = gpu.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "Try Vodka first on NVIDIA, then compare the same scene in LarpCity."
                    : "Start with LarpCity. Trial Vodka separately if its release notes cover your GPU.";
                string details = String.Format("{0:N0} / 10,000,000\nCPU SHA-256 {1:N0} MiB/s · RAM copy {2:N1} GiB/s\n{3}\n{4}",
                    score, sha, bandwidth, gpu, advice);
                window.Dispatcher.Invoke(new Action(() => Get<TextBlock>("BenchResult").Text = details));
                return "Local benchmark finished.";
            });
        }

        private async void RefreshPortWatch()
        {
            if (watchingPorts) return;
            watchingPorts = true;
            try
            {
                var rows = await Task.Run(() =>
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string json = null;
                    foreach (string url in new[] { PortWatchSite + "data/community.json",
                        "https://raw.githubusercontent.com/4lwayz/portwatch-vi/main/data/community.json" })
                    {
                        try
                        {
                            var request = (HttpWebRequest)WebRequest.Create(url);
                            request.UserAgent = "Runtime-Control/3.3.0";
                            request.Timeout = request.ReadWriteTimeout = 12000;
                            using (var response = (HttpWebResponse)request.GetResponse())
                            using (var stream = new StreamReader(response.GetResponseStream()))
                            {
                                var chars = new char[2000001];
                                int length = stream.ReadBlock(chars, 0, chars.Length);
                                if (length == chars.Length) throw new IOException("The PortWatch feed exceeded 2 million characters.");
                                json = new string(chars, 0, length);
                            }
                            break;
                        }
                        catch (WebException) { }
                    }
                    if (json == null) throw new IOException("PortWatch is unreachable.");
                    var report = SaveBridge.Map(new JavaScriptSerializer { MaxJsonLength = 2000000 }.DeserializeObject(json));
                    var result = new List<Tuple<double, string>>();
                    foreach (var entry in SaveBridge.Map(SaveBridge.Value(report, "builds")))
                    {
                        var build = SaveBridge.Map(entry.Value);
                        var lab = SaveBridge.Map(SaveBridge.Value(build, "lab"));
                        double score;
                        int evidence;
                        if (SaveBridge.Text(build, "status") != "testing" ||
                            !Int32.TryParse(SaveBridge.Text(build, "withEvidence"), out evidence) || evidence < 10 ||
                            !Double.TryParse(SaveBridge.Text(lab, "score"), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out score) || score < 0 || score > 100 ||
                            Double.IsNaN(score)) continue;
                        string name = SaveBridge.Text(build, "name");
                        result.Add(Tuple.Create(score, String.Format("{0:0.0}%   {1}   ·   {2} reports with evidence",
                            score, String.IsNullOrWhiteSpace(name) ? entry.Key : name, evidence)));
                    }
                    if (result.Count == 0) throw new IOException("The feed returned no scored builds with sufficient evidence.");
                    return result.OrderByDescending(row => row.Item1).Take(30).Select(row => row.Item2).ToArray();
                });
                Get<ListBox>("WatchResults").ItemsSource = rows;
                Get<TextBlock>("WatchUpdated").Text = "Fetched at " + DateTime.Now.ToString("g") + " · Refreshes every 10 minutes";
            }
            catch (Exception error)
            {
                Get<TextBlock>("WatchUpdated").Text = "Refresh failed. " + error.Message;
            }
            finally { watchingPorts = false; }
        }
    }
}
