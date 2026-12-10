using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GoldsmithHelper
{
    // Finding the game, reading Goldsmith's saved data, and the Goldsmith_Market addon.
    public static class Game
    {
        // Used for Goldsmith_Market.toc when Goldsmith's own .toc can't be read.
        const string DefaultInterface = "16001";
        public const string MarketAddon = "Goldsmith_Market";
        const string Placeholder = "-- Waiting for the Goldsmith Helper's first update.\r\n";

        // AddOns folders that look like World of Warcraft Forever: _forever_ installs first, then
        // other installs that already have Goldsmith.
        public static List<string> FindAddOnsFolders()
        {
            var roots = new List<string>();
            foreach (string key in new[] { @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", @"SOFTWARE\Blizzard Entertainment\World of Warcraft" })
            {
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(key))
                    {
                        string p = k == null ? null : k.GetValue("InstallPath") as string;
                        if (string.IsNullOrEmpty(p)) continue;
                        p = p.TrimEnd('\\', '/');
                        roots.Add(p);
                        string parent = Path.GetDirectoryName(p);
                        if (!string.IsNullOrEmpty(parent)) roots.Add(parent);
                    }
                }
                catch { }
            }
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles") })
                if (!string.IsNullOrEmpty(pf)) roots.Add(Path.Combine(pf, "World of Warcraft"));
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.DriveType != DriveType.Fixed) continue;
                    foreach (var sub in new[] { "World of Warcraft", @"Games\World of Warcraft", @"Program Files (x86)\World of Warcraft", @"Blizzard\World of Warcraft" })
                        roots.Add(Path.Combine(d.RootDirectory.FullName, sub));
                }
            }
            catch { }

            var forever = new List<string>();
            var withGoldsmith = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots)
            {
                if (!seen.Add(r) || !Directory.Exists(r)) continue;
                string[] flavors;
                try { flavors = Directory.GetDirectories(r); } catch { continue; }
                foreach (var f in flavors)
                {
                    string a = Path.Combine(Path.Combine(f, "Interface"), "AddOns");
                    if (!Directory.Exists(a)) continue;
                    if (Path.GetFileName(f).Equals("_forever_", StringComparison.OrdinalIgnoreCase)) { if (!forever.Contains(a)) forever.Add(a); }
                    else if (Directory.Exists(Path.Combine(a, "Goldsmith")) && !withGoldsmith.Contains(a)) withGoldsmith.Add(a);
                }
            }
            forever.AddRange(withGoldsmith);
            return forever;
        }

        // Accepts the AddOns folder itself, the Interface folder, the WoW folder or the _forever_ folder.
        public static string NormalizeAddOns(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = path.Trim().Trim('"').TrimEnd('\\', '/');
            if (Path.GetFileName(path).Equals("AddOns", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path)) return path;
            string a = Path.Combine(Path.Combine(path, "Interface"), "AddOns");
            if (Directory.Exists(a)) return a;
            a = Path.Combine(Path.Combine(Path.Combine(path, "_forever_"), "Interface"), "AddOns");
            if (Directory.Exists(a)) return a;
            if (Path.GetFileName(path).Equals("Interface", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(path, "AddOns"))) return Path.Combine(path, "AddOns");
            return null;
        }

        // The game flavor folder (e.g. _forever_) an AddOns folder belongs to.
        public static string FlavorRoot(string addOns) { return Path.GetDirectoryName(Path.GetDirectoryName(addOns)); }

        static string GoldsmithToc(string addOns) { return Path.Combine(Path.Combine(addOns, "Goldsmith"), "Goldsmith.toc"); }

        // A "## Name: value" line from a .toc file, or null.
        public static string TocField(string toc, string name)
        {
            var m = Regex.Match(toc ?? "", @"##\s*" + name + @":\s*([^\r\n]+)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        // The installed Goldsmith version: null when it isn't installed, "?" when unreadable.
        public static string InstalledGoldsmithVersion(string addOns)
        {
            try
            {
                string toc = GoldsmithToc(addOns);
                if (!File.Exists(toc)) return null;
                return TocField(File.ReadAllText(toc), "Version") ?? "?";
            }
            catch { return null; }
        }

        public class SaveInfo
        {
            public string Watch = "";       // the tracked items, see WatchItem.Parse
            public string Faction = "";
            public List<string> Files = new List<string>();     // every Goldsmith.lua, newest first
        }

        // Goldsmith saves which items matter to the player when they log out.
        public static SaveInfo ReadGoldsmithSave(string addOns)
        {
            var r = new SaveInfo();
            if (string.IsNullOrEmpty(addOns)) return r;
            string wtf = Path.Combine(Path.Combine(FlavorRoot(addOns), "WTF"), "Account");
            if (!Directory.Exists(wtf)) return r;
            var files = new List<FileInfo>();
            try
            {
                foreach (var f in Directory.GetFiles(wtf, "Goldsmith.lua", SearchOption.AllDirectories))
                    if (Path.GetFileName(Path.GetDirectoryName(f)).Equals("SavedVariables", StringComparison.OrdinalIgnoreCase)) files.Add(new FileInfo(f));
            }
            catch { }
            files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            foreach (var f in files) r.Files.Add(f.FullName);
            if (files.Count == 0) return r;
            string text;
            try { text = File.ReadAllText(files[0].FullName); } catch { return r; }
            var m = Regex.Match(text, "\\[\"helperWatch\"\\]\\s*=\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (m.Success) r.Watch = Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1");
            m = Regex.Match(text, "\\[\"helperFaction\"\\]\\s*=\\s*\"([^\"]*)\"");
            if (m.Success) r.Faction = m.Groups[1].Value;
            return r;
        }

        // Creates or refreshes Goldsmith_Market in the AddOns folder and returns the path of its Data.lua.
        public static string WriteMarketAddon(string addOns)
        {
            string dir = Path.Combine(addOns, MarketAddon);
            Directory.CreateDirectory(dir);
            string iface = null;
            try { if (File.Exists(GoldsmithToc(addOns))) iface = TocField(File.ReadAllText(GoldsmithToc(addOns)), "Interface"); } catch { }
            if (iface == null || !Regex.IsMatch(iface, "^[0-9, ]+$")) iface = DefaultInterface;
            string toc = "## Interface: " + iface + "\r\n## Title: Goldsmith Market\r\n"
                + "## Notes: Market data from the Goldsmith Helper on your PC. Optional; Goldsmith works without it.\r\n"
                + "## Version: " + AppInfo.Version + "\r\n\r\nData.lua\r\n";
            File.WriteAllText(Path.Combine(dir, MarketAddon + ".toc"), toc, Encoding.ASCII);
            string data = Path.Combine(dir, "Data.lua");
            if (!File.Exists(data)) File.WriteAllText(data, Placeholder, Encoding.ASCII);
            return data;
        }

        // True when Data.lua holds market data rather than the placeholder.
        public static bool HasMarketData(string dataLua)
        {
            return File.Exists(dataLua) && new FileInfo(dataLua).Length > Placeholder.Length;
        }

        public static void RemoveMarketAddon(string addOns)
        {
            if (string.IsNullOrEmpty(addOns)) return;
            string dir = Path.Combine(addOns, MarketAddon);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}
