using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SaveStudio
{
    internal sealed class Slot
    {
        public string Folder, Container, Version;
        public string Name { get; set; }
        public string Title { get { return Container.Split('~')[0]; } }
        public string Display { get { return String.IsNullOrWhiteSpace(Name) ? Title : Name; } }
        public string Details { get { return (Title == "SARC0015" ? "Autosave" : Title) + "  ·  " + Changed.ToString("MMM d, yyyy"); } }
        public int Revision;
        public DateTime Changed;
    }

    internal static class Engine
    {
        public const string TitleId = "7952987A";
        public const string AccountId = "0009000000000001";
        public const string Scid = "00000000-0000-0000-0000-00007952987a";
        public static readonly string Downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        public static readonly string DefaultLarp = Path.Combine(Downloads, "larp-v1.3.0-amd-windows-amd-FULL", "Larp");
        public static readonly string Settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LarpSaveStudio");
        public const string GameRoot = @"C:\Games\Grand Theft Auto VI\game";
        private static readonly Regex ContainerName = new Regex(@"^SARC[0-9]{4}~[0-9a-f]{16}$", RegexOptions.IgnoreCase);
        internal static readonly string[] SlotParts = { "0", "1", "manifest" };
        private static readonly Regex WindowsName = new Regex(@"^[^<>:""/\\|?*\x00-\x1f]+$");
        private static readonly Regex Reserved = new Regex(@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\.|$)", RegexOptions.IgnoreCase);

        public static string Profile(string larp) { return Path.Combine(larp, "data", TitleId); }
        public static string BackupRoot(string larp) { return Path.Combine(larp, "data", "SaveStudio-backups"); }
        public static bool IsLarp(string dir)
        {
            return !String.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, @"bin\larp.exe"))
                && File.Exists(Path.Combine(dir, @"bin\launch.ps1")) && File.Exists(Path.Combine(dir, "series-s.cmd"))
                && File.Exists(Path.Combine(dir, "series-x.cmd"));
        }

        private static bool IsLink(string path) { return (File.GetAttributes(NativePath(path)) & FileAttributes.ReparsePoint) != 0; }

        private static string NativePath(string path)
        {
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.Length < 240) return path;
            string full = Path.GetFullPath(path);
            return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
        }

        internal static void CheckPath(string path)
        {
            string full = Path.GetFullPath(path);
            for (string parent = full; !String.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
            {
                if ((Directory.Exists(NativePath(parent)) || File.Exists(NativePath(parent))) && IsLink(parent))
                    throw new IOException("A linked file or folder was skipped: " + parent);
            }
        }

        internal static bool SafeEntry(string name)
        {
            return name.Split('/').All(x => WindowsName.IsMatch(x) && !Reserved.IsMatch(x) &&
                !x.EndsWith(".") && !x.EndsWith(" ") && x.IndexOfAny(new[] { '[', ']' }) < 0);
        }

        public static List<Slot> ListSlots(string larp)
        {
            string root = Path.Combine(Profile(larp), "saves", AccountId, Scid);
            if (!Directory.Exists(root)) return new List<Slot>();
            CheckPath(root);
            var slots = new List<Slot>();
            foreach (string container in Directory.GetDirectories(root))
            {
                if (!ContainerName.IsMatch(Path.GetFileName(container)) || IsLink(container)) continue;
                Slot latest = null;
                foreach (string version in Directory.GetDirectories(container))
                {
                    string label = Path.GetFileName(version);
                    int revision;
                    if (!Regex.IsMatch(label, @"^v[1-9][0-9]*$") || !Int32.TryParse(label.Substring(1), out revision) ||
                        IsLink(version) || (latest != null && latest.Revision >= revision)) continue;
                    if (!SlotParts.All(part =>
                    {
                        var file = new FileInfo(NativePath(Path.Combine(version, part)));
                        return file.Exists && file.Length > 0 && !IsLink(file.FullName);
                    })) continue;
                    latest = new Slot { Folder = version, Container = Path.GetFileName(container), Version = label,
                        Revision = revision, Changed = File.GetLastWriteTime(NativePath(Path.Combine(version, "0"))) };
                }
                if (latest != null) slots.Add(latest);
            }
            return slots.OrderByDescending(s => s.Changed).ToList();
        }

        internal static string SlotFingerprint(string folder)
        {
            return String.Join(":", SlotParts.Select(part => ReleaseEngine.Hash(NativePath(Path.Combine(folder, part)))));
        }

        public static void EnsureClosed()
        {
            foreach (string name in new[] { "larp", "vodka", "game_scarlett_master", "darner", "victory", "foxhound" })
            {
                var running = Process.GetProcessesByName(name);
                foreach (var p in running) p.Dispose();
                if (running.Length > 0) throw new IOException("Close the game and its runner before changing saves.");
            }
        }

        internal static void CopyTree(string source, string target)
        {
            if (!Directory.Exists(NativePath(source))) return;
            if (IsLink(source)) throw new IOException("The save contains a linked folder: " + source);
            Directory.CreateDirectory(NativePath(target));
            foreach (string file in Directory.GetFiles(NativePath(source)))
            {
                if (IsLink(file)) throw new IOException("The save contains a linked file: " + file);
                File.Copy(NativePath(file), NativePath(Path.Combine(target, Path.GetFileName(file))));
            }
            foreach (string folder in Directory.GetDirectories(NativePath(source)))
                CopyTree(folder, Path.Combine(target, Path.GetFileName(folder)));
        }

        public static void InstallEdit(string larp, Slot selected, string output, string fingerprint)
        {
            Change(larp, stage =>
            {
                var current = ListSlots(larp).FirstOrDefault(s => s.Container == selected.Container);
                if (current == null || current.Version != selected.Version)
                    throw new IOException("The game wrote a newer save. Reopen the slot before editing.");
                string version = Path.Combine(stage, "saves", AccountId, Scid, selected.Container, selected.Version);
                if (!String.Equals(SlotFingerprint(version), fingerprint, StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(SlotFingerprint(current.Folder), fingerprint, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The save changed. Reopen the slot before editing.");
                foreach (string part in SlotParts)
                    File.Copy(Path.Combine(output, part), NativePath(Path.Combine(version, part)), true);
            });
        }

        public static List<string> Backups(string larp)
        {
            string root = BackupRoot(larp);
            return Directory.Exists(root) ? Directory.GetDirectories(root).Where(p => !IsLink(p)
                && Regex.IsMatch(Path.GetFileName(p), @"^\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}-\d{3}_[a-f0-9]{8}$"))
                .OrderByDescending(p => p, StringComparer.Ordinal).ToList() : new List<string>();
        }

        public static string Snapshot(string larp)
        {
            if (!Directory.Exists(Profile(larp))) throw new IOException("There is no LARP profile to back up yet.");
            return Change(larp, _ => { }, true);
        }

        public static string Restore(string larp, string backup)
        {
            if (!Backups(larp).Contains(backup, StringComparer.OrdinalIgnoreCase))
                throw new IOException("This backup is no longer available.");
            CheckPath(backup);
            return Change(larp, stage =>
            {
                if (!Directory.Exists(Profile(larp)))
                {
                    CopyTree(backup, stage);
                    return;
                }
                foreach (string name in new[] { "saves", "storage" })
                {
                    string target = Path.Combine(stage, name);
                    if (Directory.Exists(NativePath(target))) Directory.Delete(NativePath(target), true);
                    CopyTree(Path.Combine(backup, name), target);
                }
            });
        }

        private static string Change(string larp, Action<string> edit, bool backupOnly = false)
        {
            if (!IsLarp(larp)) throw new IOException("Choose the LARP folder that contains the bundled launchers.");
            EnsureClosed();
            string profile = Profile(larp);
            string backupRoot = BackupRoot(larp);
            CheckPath(profile);
            CheckPath(backupRoot);
            string id = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string stage = Path.Combine(Path.GetDirectoryName(profile), ".SaveStudio-stage-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string backup = Path.Combine(backupRoot, id);
            Directory.CreateDirectory(backupRoot);
            CheckPath(Path.Combine(backupRoot, "profile.lock"));
            using (var gate = new FileStream(Path.Combine(backupRoot, "profile.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                bool moved = false;
                try
                {
                    Directory.CreateDirectory(stage);
                    CopyTree(profile, stage);
                    edit(stage);
                    EnsureClosed();
                    if (backupOnly)
                    {
                        Directory.Move(stage, backup);
                        return backup;
                    }
                    if (Directory.Exists(profile)) { Directory.Move(profile, backup); moved = true; }
                    Directory.Move(stage, profile);
                    return moved ? backup : null;
                }
                catch
                {
                    if (moved && !Directory.Exists(profile))
                    {
                        try { Directory.Move(backup, profile); }
                        catch (IOException) { throw new IOException("The original profile is backed up at " + backup + ". Use Backups to restore it."); }
                    }
                    throw;
                }
                finally
                {
                    if (Directory.Exists(stage))
                        try { Directory.Delete(NativePath(stage), true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }

    }
}
