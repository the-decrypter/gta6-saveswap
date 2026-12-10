using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SaveStudio
{
    public sealed class GitRelease
    {
        public string tag_name { get; set; }
        public bool prerelease { get; set; }
        public bool draft { get; set; }
        public string body { get; set; }
        public GitAsset[] assets { get; set; }
    }

    public sealed class GitAsset
    {
        public string name { get; set; }
        public string digest { get; set; }
        public long size { get; set; }
        public string browser_download_url { get; set; }
    }

    internal sealed class Release
    {
        public string Tag, Edition, FileName, Checksum;
        public Uri Download;
        public long Size;
        public bool Preview;
        public string Title { get { return Tag + "  /  " + Edition; } }
        public string Details { get { return (Preview ? "Preview build" : "Stable build") + "  •  " + (Size / (1024d * 1024)).ToString("0") + " MB"; } }
        public string ReleasePage { get { return ReleaseEngine.ReleasesPage + "/tag/" + Tag; } }
    }

    internal static class ReleaseEngine
    {
        public const string ReleasesPage = "https://github.com/larpcity/larp/releases";
        private const string Api = "https://api.github.com/repos/larpcity/larp/releases";
        private const long ZipLimit = 768L * 1024 * 1024;
        private static readonly Regex VersionTag = new Regex(@"^v(?<version>\d+\.\d+\.\d+)(?:-(?<edition>amd|arc|linux))?(?:-rc\.(?<rc>\d+))?$", RegexOptions.IgnoreCase);
        private static readonly Regex Sha = new Regex("^[a-f0-9]{64}$", RegexOptions.IgnoreCase);

        public static string GraphicsAdapter()
        {
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                using (var rows = search.Get())
                {
                    var adapters = new List<string>();
                    foreach (ManagementBaseObject row in rows)
                        using (row) if (row["Name"] is string) adapters.Add((string)row["Name"]);
                    return adapters.FirstOrDefault(name => name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0) ?? adapters.FirstOrDefault() ?? "Unknown GPU";
                }
            }
            catch (ManagementException) { return "Unknown GPU"; }
            catch (UnauthorizedAccessException) { return "Unknown GPU"; }
        }

        public static string EditionFor(string graphics, string fallback)
        {
            if (graphics.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) return "NVIDIA";
            if (graphics.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) return "AMD";
            if (graphics.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0) return "Intel Arc";
            return String.IsNullOrEmpty(fallback) ? "NVIDIA" : fallback;
        }

        public static string BuildEdition(string banner)
        {
            if (banner.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0) return "AMD";
            if (banner.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0) return "Intel Arc";
            if (banner.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) return "NVIDIA";
            return "";
        }

        public static string BuildBanner(string folder)
        {
            string build = Path.Combine(folder, "BUILD.txt");
            return File.Exists(build) ? (File.ReadLines(build).FirstOrDefault() ?? "") : "";
        }

        private static Match ParseBuild(string banner)
        {
            foreach (string word in banner.Split(' '))
            {
                Match match = VersionTag.Match(word);
                if (match.Success) return match;
            }
            return VersionTag.Match("");
        }

        public static bool CanInstall(Release release, string folder)
        {
            string banner = BuildBanner(folder);
            Match candidate = VersionTag.Match(release.Tag), current = ParseBuild(banner);
            if (!candidate.Success) return false;
            if (!current.Success) return true;
            int version = Version.Parse(candidate.Groups["version"].Value).CompareTo(Version.Parse(current.Groups["version"].Value));
            if (version != 0) return version > 0;
            int currentRc = current.Groups["rc"].Success ? Int32.Parse(current.Groups["rc"].Value) : Int32.MaxValue;
            int newRc = candidate.Groups["rc"].Success ? Int32.Parse(candidate.Groups["rc"].Value) : Int32.MaxValue;
            if (newRc != currentRc) return newRc > currentRc;
            string installedEdition = BuildEdition(banner);
            if (String.IsNullOrEmpty(installedEdition) && (release.Edition == "NVIDIA" || release.Edition == "AMD"))
                return false;
            return installedEdition != release.Edition;
        }

        public static List<Release> Check(string edition, bool previews)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var latest = json.Deserialize<GitRelease>(ReadMetadata(Api + "/latest"));
            var entries = new List<GitRelease> { latest };
            if (previews)
            {
                try { entries.AddRange(json.Deserialize<GitRelease[]>(ReadMetadata(Api + "?per_page=30"))); }
                catch (WebException) { }
                // Use the release feed when the API list returns no matching preview.
                if (!entries.Any(e => e.prerelease && FindPackage(e, edition, true) != null))
                {
                    string feed = ReadMetadata(ReleasesPage + ".atom");
                    string suffix = edition == "AMD" ? "-amd" : edition == "Intel Arc" ? "-arc" : "";
                    var tags = Regex.Matches(feed, @"/larpcity/larp/releases/tag/(v\d+\.\d+\.\d+(?:-(?:amd|arc|linux))?-rc\.\d+)(?=[""'\s<])")
                        .Cast<Match>().Select(m => VersionTag.Match(m.Groups[1].Value))
                        .Where(m => m.Success)
                        .OrderByDescending(m => Version.Parse(m.Groups["version"].Value))
                        .ThenByDescending(m => Int32.Parse(m.Groups["rc"].Value))
                        .Select(m => "v" + m.Groups["version"].Value + suffix + "-rc." + m.Groups["rc"].Value)
                        .Distinct().Take(4);
                    foreach (string tag in tags)
                    {
                        try { entries.Add(json.Deserialize<GitRelease>(ReadMetadata(Api + "/tags/" + tag))); }
                        catch (WebException error)
                        {
                            using (var response = error.Response as HttpWebResponse)
                                if (response == null || response.StatusCode != HttpStatusCode.NotFound) throw;
                        }
                    }
                }
            }

            return entries.Select(e => FindPackage(e, edition, previews)).Where(r => r != null)
                .GroupBy(r => r.Tag, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderByDescending(r => Version.Parse(VersionTag.Match(r.Tag).Groups["version"].Value))
                .ThenBy(r => r.Preview)
                .ThenByDescending(r => { int rc; return Int32.TryParse(VersionTag.Match(r.Tag).Groups["rc"].Value, out rc) ? rc : 0; }).ToList();
        }

        private static Release FindPackage(GitRelease release, string edition, bool previews)
        {
            if (release == null || release.draft || (release.prerelease && !previews) ||
                !VersionTag.IsMatch(release.tag_name ?? "") || release.assets == null) return null;
            string suffix = edition == "AMD" ? "windows-amd-FULL.zip" :
                edition == "Intel Arc" ? "windows-arc-FULL.zip" : "windows-FULL.zip";
            // A combined stable release uses an edition label in its AMD archive name, not in the tag.
            var asset = release.assets.FirstOrDefault(a => Regex.IsMatch(a.name ?? "",
                "^larp-" + Regex.Escape(release.tag_name) + "(?:-amd|-arc)?-" + Regex.Escape(suffix) + "$",
                RegexOptions.IgnoreCase));
            if (asset == null && edition == "AMD" && !release.prerelease)
            {
                asset = release.assets.FirstOrDefault(a => Regex.IsMatch(a.name ?? "",
                    "^larp-" + Regex.Escape(release.tag_name) + "-windows-FULL\\.zip$",
                    RegexOptions.IgnoreCase));
            }
            if (asset == null || asset.size <= 0 || asset.size > ZipLimit) return null;
            Uri url;
            if (!Uri.TryCreate(asset.browser_download_url, UriKind.Absolute, out url) || url.Scheme != Uri.UriSchemeHttps ||
                url.Host != "github.com" || url.AbsolutePath != "/larpcity/larp/releases/download/" + release.tag_name + "/" + asset.name)
                return null;
            string digest = (asset.digest ?? "").Replace("sha256:", "");
            if (!Sha.IsMatch(digest))
            {
                digest = Regex.Match(release.body ?? "", Regex.Escape(asset.name) + @"[\s`|]+([A-Fa-f0-9]{64})(?![a-f0-9])").Groups[1].Value;
                if (!Sha.IsMatch(digest)) return null;
            }
            return new Release { Tag = release.tag_name, Edition = edition, FileName = asset.name, Size = asset.size, Checksum = digest,
                Download = url, Preview = release.prerelease };
        }

        private static HttpWebResponse Request(string url)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LARP-Launcher/2.0";
            request.Timeout = 18000;
            request.ReadWriteTimeout = 20000;
            request.MaximumAutomaticRedirections = 5;
            return (HttpWebResponse)request.GetResponse();
        }

        private static string ReadMetadata(string url)
        {
            using (var response = Request(url))
            using (var output = new MemoryStream())
            {
                Copy(response.GetResponseStream(), output, 8 * 1024 * 1024);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        public static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (Stream input = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        }

        private static void Copy(Stream input, Stream output, long limit)
        {
            byte[] buffer = new byte[128 * 1024];
            for (int read; (read = input.Read(buffer, 0, buffer.Length)) > 0;)
            {
                limit -= read;
                if (limit < 0) throw new InvalidDataException("The download exceeded its expected size.");
                output.Write(buffer, 0, read);
            }
        }

        public static string SuggestedDestination(string current, Release release)
        {
            string parent = Path.GetDirectoryName(current.TrimEnd('\\'));
            if (Path.GetFileName(parent).StartsWith("larp-v", StringComparison.OrdinalIgnoreCase))
                parent = Path.GetDirectoryName(parent);
            string label = release.Edition.ToLowerInvariant().Replace(" ", "-");
            string prefix = Path.Combine(parent, "larp-" + release.Tag + "-" + label);
            string destination = prefix;
            for (int i = 2; Directory.Exists(destination) || File.Exists(destination); i++)
                destination = prefix + "-" + i;
            return Path.Combine(destination, "Larp");
        }

        public static void Install(string source, string destination, Release release, Action<string> report, string existingZip = null)
        {
            if (source != null && !Engine.IsLarp(source)) throw new IOException("Select an existing LARP installation first.");
            Engine.EnsureClosed();
            string targetRoot = Path.GetDirectoryName(Path.GetFullPath(destination));
            string parent = Path.GetDirectoryName(targetRoot);
            if (String.IsNullOrEmpty(parent) || Directory.Exists(targetRoot) || File.Exists(targetRoot))
                throw new IOException("The destination must be a new folder.");
            if (source != null)
            {
                string prefix = Path.GetFullPath(source).TrimEnd('\\') + "\\";
                if ((targetRoot + "\\").StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Choose a location outside the current LARP folder.");
                Engine.CheckPath(source);
            }
            Engine.CheckPath(parent);
            string staging = Path.Combine(parent, ".larp-stage-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            string clone = Path.Combine(staging, "Larp");
            string zip = existingZip ?? Path.Combine(staging, "release.zip");
            Directory.CreateDirectory(staging);
            string clean = Path.Combine(staging, "package");
            try
            {
                if (existingZip == null)
                {
                    report("Downloading " + release.FileName + "…");
                    using (var response = Request(release.Download.AbsoluteUri))
                    {
                        if (response.ResponseUri.Scheme != Uri.UriSchemeHttps)
                            throw new IOException("The download was redirected away from HTTPS.");
                        using (Stream body = response.GetResponseStream())
                        using (Stream output = File.Create(zip)) Copy(body, output, release.Size);
                    }
                }
                report("Verifying the release checksum…");
                if (new FileInfo(zip).Length != release.Size ||
                    !String.Equals(Hash(zip), release.Checksum, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The ZIP does not match the official SHA-256 checksum.");
                ExtractPackage(zip, clean, source == null);
                string banner = BuildBanner(clean);
                Match version = ParseBuild(banner), expected = VersionTag.Match(release.Tag);
                if (!Engine.IsLarp(clean) || !version.Success || !expected.Success ||
                    version.Groups["version"].Value != expected.Groups["version"].Value ||
                    version.Groups["rc"].Value != expected.Groups["rc"].Value || BuildEdition(banner) != release.Edition)
                    throw new InvalidDataException("The package does not contain the requested LARP build.");
                string exeSha = Regex.Match(File.ReadAllText(Path.Combine(clean, "BUILD.txt")), @"(?im)^larp\.exe SHA-256:\s*([0-9a-f]{64})\b").Groups[1].Value;
                if (!Sha.IsMatch(exeSha) || !String.Equals(Hash(Path.Combine(clean, @"bin\larp.exe")), exeSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The extracted LARP executable does not match BUILD.txt.");

                Engine.EnsureClosed();
                if (source == null)
                {
                    Directory.Move(clean, clone);
                }
                else
                {
                    report("Copying your LARP installation, including saves, settings and cache…");
                    Engine.CopyTree(source, clone);
                    report("Applying the official release files to the copy…");
                    foreach (string file in Directory.EnumerateFiles(clean, "*", SearchOption.AllDirectories))
                    {
                        string relative = file.Substring(clean.Length + 1);
                        string target = Path.Combine(clone, relative);
                        if (KeepUserFile(relative) && File.Exists(target)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal);
                        File.Copy(file, target, true);
                    }
                    Engine.EnsureClosed();
                }
                Directory.CreateDirectory(targetRoot);
                try { Directory.Move(clone, destination); }
                catch
                {
                    if (!Directory.EnumerateFileSystemEntries(targetRoot).Any()) Directory.Delete(targetRoot);
                    throw;
                }
            }
            finally
            {
                if (Directory.Exists(staging))
                    try { Directory.Delete(staging, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static bool KeepUserFile(string relative)
        {
            return new[] { "options.ini", "controls.ini", "game-dir.txt", "user.ps1", "user.env" }
                .Contains(relative, StringComparer.OrdinalIgnoreCase);
        }

        private static void ExtractPackage(string zip, string clean, bool fresh)
        {
            using (var archive = ZipFile.OpenRead(zip))
            {
                if (archive.Entries.Count > 15000) throw new InvalidDataException("The release ZIP contains too many entries.");
                long remaining = 2L * 1024 * 1024 * 1024;
                foreach (var item in archive.Entries)
                {
                    string name = item.FullName.Replace('\\', '/');
                    if (!name.StartsWith("Larp/", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The release ZIP has an unexpected root folder.");
                    string relative = name.Substring(5);
                    if (relative.Length == 0 || relative.EndsWith("/")) continue;
                    if (!Engine.SafeEntry(relative) || ((item.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                        throw new InvalidDataException("The release ZIP has an invalid file path.");
                    if (!fresh && new[] { "data", "cache", "logs", "mods" }.Contains(relative.Split('/')[0], StringComparer.OrdinalIgnoreCase))
                        continue;
                    remaining -= item.Length;
                    if (remaining < 0) throw new InvalidDataException("The release ZIP exceeds the allowed size.");
                    string file = Path.Combine(clean, relative.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (Stream source = item.Open())
                    using (Stream output = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
                        Copy(source, output, item.Length);
                }
            }
        }
    }
}
