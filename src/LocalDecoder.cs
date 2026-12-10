using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        public static Dictionary<string, object> Inspect(string source, bool slot)
        {
            string fingerprint = (slot ? Engine.SlotFingerprint(source) : ReleaseEngine.Hash(source)).ToLowerInvariant();
            string key = slot ? ReleaseEngine.Hash(SaveBridge.FormatFile) : "jsav";
            string folder = Path.Combine(Engine.Settings, "decoded-3.1");
            // A slot can acquire a new version folder each time the game saves.
            string identity = Path.GetFullPath(slot ? Path.GetDirectoryName(source) : source).ToUpperInvariant();
            string name;
            using (var sha = SHA256.Create())
                name = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
            string path = Path.Combine(folder, name + ".json");
            bool existed = File.Exists(path);
            var json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            if (existed)
            {
                try
                {
                    var entry = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                    if (entry != null && SaveBridge.Text(entry, "fingerprint") == fingerprint &&
                        SaveBridge.Text(entry, "format") == key && SaveBridge.Value(entry, "report") is Dictionary<string, object>)
                    {
                        entry["decodeStatus"] = "Already decoded";
                        return entry;
                    }
                }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (UnauthorizedAccessException) { }
            }
            var result = SaveBridge.Call("inspect", "source", source, "larp", slot, "keys", SaveBridge.FormatFile);
            if (SaveBridge.Text(result, "fingerprint") != fingerprint)
                throw new IOException("The game changed this save while it was opening. Rescan to load the latest version.");
            result["format"] = key;
            result["decodeStatus"] = existed ? "Updated save decoded" : "Decoded";
            string stage = path + Guid.NewGuid().ToString("N");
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
