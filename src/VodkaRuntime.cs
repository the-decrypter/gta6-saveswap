using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SaveStudio
{
    internal static class VodkaRuntime
    {
        internal const string Releases = "https://github.com/skuza-oss/vodka/releases";
        internal static readonly string Root = Path.Combine(Engine.Settings, "Vodka");
        internal static readonly string Versions = Path.Combine(Root, "versions");
        private const string Package = "vodka-win64.zip";
        private const long MaxPackage = 256L * 1024 * 1024;

        internal static Version ParseVersion(string tag)
        {
            Version version;
            return tag != null && Regex.IsMatch(tag, @"^v[0-9]+\.[0-9]+\.[0-9]+$") &&
                Version.TryParse(tag.Substring(1), out version) ? version : null;
        }

        internal static bool Ready(string directory)
        {
            return File.Exists(Path.Combine(directory, "vodka.exe")) &&
                Directory.Exists(Path.Combine(directory, "shader-replace"));
        }

        private static HttpWebResponse Request(string address)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "LARP-Control/3.3.0";
            request.Timeout = 20000;
            request.ReadWriteTimeout = 20000;
            var response = (HttpWebResponse)request.GetResponse();
            if (response.ResponseUri.Scheme == Uri.UriSchemeHttps) return response;
            response.Dispose();
            throw new IOException("Vodka redirected the request away from HTTPS.");
        }

        internal static GitRelease Latest()
        {
            GitRelease release;
            using (var response = Request("https://api.github.com/repos/skuza-oss/vodka/releases/latest"))
            using (var reader = new StreamReader(response.GetResponseStream()))
                release = new JavaScriptSerializer().Deserialize<GitRelease>(reader.ReadToEnd());
            if (release == null || release.draft || release.prerelease || ParseVersion(release.tag_name) == null)
                throw new IOException("Vodka did not return a supported stable release.");
            PackageAsset(release);
            return release;
        }

        private static GitAsset PackageAsset(GitRelease release)
        {
            var asset = (release.assets ?? new GitAsset[0]).SingleOrDefault(a => a.name == Package);
            if (asset == null || asset.size <= 0 || asset.size > MaxPackage ||
                asset.browser_download_url != Releases + "/download/" + release.tag_name + "/" + Package ||
                !Regex.IsMatch(asset.digest ?? "", "^sha256:[0-9a-fA-F]{64}$"))
                throw new IOException("The upstream release does not have a verified Windows package.");
            return asset;
        }

        internal static void Install(GitRelease release, Action<string> status)
        {
            var asset = PackageAsset(release);
            string destination = Path.Combine(Versions, release.tag_name);
            Directory.CreateDirectory(Versions);
            Engine.CheckPath(Versions);
            if (Ready(destination)) return;
            string staging = Path.Combine(Versions, ".download-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            string archive = Path.Combine(staging, Package);
            string payload = Path.Combine(staging, "payload");
            try
            {
                status("Downloading Vodka " + release.tag_name + "…");
                using (var response = Request(asset.browser_download_url))
                using (var input = response.GetResponseStream())
                using (var output = File.Create(archive))
                {
                    var buffer = new byte[65536];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (output.Length + count > asset.size) throw new IOException("The Vodka download exceeded its advertised size.");
                        output.Write(buffer, 0, count);
                    }
                }
                if (new FileInfo(archive).Length != asset.size ||
                    !String.Equals(ReleaseEngine.Hash(archive), asset.digest.Substring(7), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The Vodka archive did not match GitHub's SHA-256 checksum.");

                status("Extracting the verified Vodka release…");
                Directory.CreateDirectory(payload);
                using (var zip = ZipFile.OpenRead(archive))
                {
                    long remaining = 768L * 1024 * 1024;
                    if (zip.Entries.Count > 12000) throw new IOException("Too many entries in the Vodka archive.");
                    foreach (var entry in zip.Entries)
                    {
                        string name = entry.FullName.Replace('\\', '/').TrimEnd('/');
                        if (!Engine.SafeEntry(name) || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                            throw new IOException("The Vodka archive contains an unsafe entry.");
                        if (String.IsNullOrEmpty(entry.Name)) continue;
                        remaining -= entry.Length;
                        if (remaining < 0) throw new IOException("The expanded Vodka package is too large.");
                        string file = Path.Combine(payload, name.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(file));
                        entry.ExtractToFile(file);
                    }
                }
                if (!Ready(payload)) throw new IOException("The Vodka package is missing its runtime or shaders.");
                try { Directory.Move(payload, destination); }
                catch (IOException) { if (!Ready(destination)) throw; }
            }
            finally
            {
                try { Directory.Delete(staging, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static string SharedFolder(string folder)
        {
            string path = Path.Combine(Root, folder);
            Engine.CheckPath(path);
            Directory.CreateDirectory(path);
            return path;
        }

        internal static ProcessStartInfo Launch(string version, string game, string console, int? budget, bool skipIntro)
        {
            string directory = Path.Combine(Versions, version);
            if (ParseVersion(version) == null || !Ready(directory)) throw new IOException("Install a Vodka version first.");
            Engine.CheckPath(directory);
            string executable = Path.Combine(game ?? "", "game_scarlett_master.exe");
            if (!Path.IsPathRooted(executable) || !File.Exists(executable)) throw new IOException("Choose your game folder first.");
            string args = "run \"" + executable + "\" --execute --console " + console;
            if (budget.HasValue) args += " --stream-budget " + budget.Value.ToString(CultureInfo.InvariantCulture);
            if (skipIntro) args += " -- -skipToIIS";
            var start = new ProcessStartInfo(Path.Combine(directory, "vodka.exe"), args)
                { WorkingDirectory = directory, UseShellExecute = false };
            start.EnvironmentVariables["LARP_GAME_DIR"] = game;
            start.EnvironmentVariables["LARP_DATA_DIR"] = SharedFolder("data");
            start.EnvironmentVariables["LARP_CACHE_DIR"] = SharedFolder("cache");
            start.EnvironmentVariables["LARP_MODS_DIR"] = SharedFolder("mods");
            foreach (string runtime in new[] { "dlss", "fsr", "xess" })
            {
                string shared = SharedFolder(runtime);
                string path = new[] { shared, Path.Combine(directory, runtime), Path.Combine(game, runtime) }
                    .FirstOrDefault(candidate => Directory.Exists(candidate) && Directory.EnumerateFiles(candidate, "*.dll").Any());
                if (path != null) start.EnvironmentVariables["LARP_" + runtime.ToUpperInvariant() + "_PATH"] = path;
            }
            start.EnvironmentVariables["LARP_SHADER_REPLACE"] = Path.Combine(directory, "shader-replace");
            return start;
        }
    }
}
