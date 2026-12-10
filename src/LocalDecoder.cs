using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace SaveStudio
{
    internal static class LocalDecoder
    {
        public static string Title(string file)
        {
            try
            {
                using (var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(stream))
                {
                    if (stream.Length < 0x170 || Encoding.ASCII.GetString(reader.ReadBytes(4)) != "ASAV") return null;
                    stream.Position = 0x28;
                    return Encoding.Unicode.GetString(reader.ReadBytes(256)).Split('\0')[0].Trim();
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public static string CurrentFingerprint(string source, bool slot)
        {
            return (slot ? Engine.SlotFingerprint(source) : ReleaseEngine.Hash(source)).ToLowerInvariant();
        }

        public static Dictionary<string, object> Inspect(string source, bool slot, string lang = "en", bool forceRefresh = false)
        {
            var watch = Stopwatch.StartNew();
            string fingerprint = CurrentFingerprint(source, slot);
            string key = slot ? ReleaseEngine.Hash(SaveBridge.FormatFile) : "jsav";
            string folder = Path.Combine(Engine.Settings, "decoded-3.1");
            string identity = Path.GetFullPath(slot ? Path.GetDirectoryName(source) : source).ToUpperInvariant();
            string name;
            using (var sha = SHA256.Create())
                name = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
            string path = Path.Combine(folder, name + ".json");
            bool existed = File.Exists(path);
            bool fingerprintChanged = false;
            var json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

            if (existed && !forceRefresh)
            {
                try
                {
                    var entry = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                    if (entry != null && SaveBridge.Value(entry, "report") is Dictionary<string, object>)
                    {
                        if (SaveBridge.Text(entry, "fingerprint") == fingerprint && SaveBridge.Text(entry, "format") == key)
                        {
                            watch.Stop();
                            entry["decodeKind"] = "cached";
                            entry["decodeStatus"] = "Cached decode reused (" + watch.ElapsedMilliseconds + " ms)";
                            return entry;
                        }
                        fingerprintChanged = SaveBridge.Text(entry, "fingerprint") != fingerprint;
                    }
                }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (UnauthorizedAccessException) { }
            }

            var result = SaveBridge.Call("inspect", "source", source, "larp", slot, "keys", SaveBridge.FormatFile, "lang", lang);
            if (SaveBridge.Text(result, "fingerprint") != fingerprint)
                throw new IOException("The game modified this save while it was opening. Rescan to load the latest revision.");

            watch.Stop();
            result["format"] = key;
            result["decodedAtUtc"] = DateTime.UtcNow.ToString("o");
            string elapsed = (watch.ElapsedMilliseconds / 1000.0).ToString("0.1") + " s";
            if (forceRefresh)
            {
                result["decodeKind"] = "refreshed";
                result["decodeStatus"] = "Re-decoded from disk (" + elapsed + ")";
            }
            else if (fingerprintChanged)
            {
                result["decodeKind"] = "changed";
                result["decodeStatus"] = "Save changed on disk · Fresh decode (" + elapsed + ")";
            }
            else
            {
                result["decodeKind"] = "fresh";
                result["decodeStatus"] = "Decoded (" + elapsed + ")";
            }

            string stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(stage, json.Serialize(result));
                if (File.Exists(path)) File.Replace(stage, path, null);
                else File.Move(stage, path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { if (File.Exists(stage)) File.Delete(stage); }
            return result;
        }
    }
}
