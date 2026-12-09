// Goldsmith Helper: everything except the windows. Settings, keys, the game
// folder, downloads from Blizzard and Undermine, and one update run.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    public static class Paths
    {
        public static string DataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoldsmithHelper");
        public static readonly string DefaultInstallDir = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), "Goldsmith Helper");
        // Where the app is installed. Setup lets the player choose it; later runs read it back from
        // the Installed apps entry (Installer.UseRegisteredLocation).
        public static string InstallDir = DefaultInstallDir;
        public static string InstalledExe { get { return Path.Combine(InstallDir, "GoldsmithHelper.exe"); } }
        public static string Config { get { return Path.Combine(DataRoot, "config.json"); } }
        public static string State { get { return Path.Combine(DataRoot, "state.json"); } }
        public static string LogFile { get { return Path.Combine(DataRoot, "helper.log"); } }
        public static string Houses { get { return Path.Combine(DataRoot, "data"); } }
        public static string Backups { get { return Path.Combine(DataRoot, "backups"); } }
    }

    public static class Log
    {
        static readonly object Lock = new object();
        public static event Action<string> Written;

        // Swaps the player's own profile folder for %USERPROFILE%, so a log they share doesn't show
        // their Windows user name.
        public static string Scrub(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return msg;
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home) && home.Length > 3)
                    msg = System.Text.RegularExpressions.Regex.Replace(msg, System.Text.RegularExpressions.Regex.Escape(home), "%USERPROFILE%", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                string user = Environment.UserName;
                if (!string.IsNullOrEmpty(user) && user.Length >= 3)
                    msg = System.Text.RegularExpressions.Regex.Replace(msg, @"(?<=[\\/])" + System.Text.RegularExpressions.Regex.Escape(user) + @"(?=[\\/]|$)", "%USERNAME%", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            catch { }
            return msg;
        }

        public static void Write(string msg)
        {
            lock (Lock)
            {
                try
                {
                    Directory.CreateDirectory(Paths.DataRoot);
                    var f = new FileInfo(Paths.LogFile);
                    if (f.Exists && f.Length > 1024 * 1024)
                    {
                        string old = Path.Combine(Paths.DataRoot, "helper.old.log");
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(Paths.LogFile, old);
                    }
                    File.AppendAllText(Paths.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Scrub(msg) + Environment.NewLine);
                }
                catch { }
            }
            var w = Written;
            if (w != null) w(msg);
        }

        public static string[] Tail(int n)
        {
            try
            {
                if (!File.Exists(Paths.LogFile)) return new string[0];
                var lines = File.ReadAllLines(Paths.LogFile);
                int start = Math.Max(0, lines.Length - n);
                var r = new string[lines.Length - start];
                Array.Copy(lines, start, r, 0, r.Length);
                return r;
            }
            catch { return new string[0]; }
        }
    }

    public static class Secret
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Goldsmith Helper key");

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            try
            {
                byte[] dec = ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(dec);
            }
            catch { return ""; }
        }
    }

    // Finding the game, reading Goldsmith's saved data, writing the market addon.
    public static class Game
    {
        public static List<string> FindAddOnsFolders()
        {
            var roots = new List<string>();
            foreach (string key in new[] { @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", @"SOFTWARE\Blizzard Entertainment\World of Warcraft" })
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key))
                    {
                        string p = k == null ? null : k.GetValue("InstallPath") as string;
                        if (!string.IsNullOrEmpty(p))
                        {
                            p = p.TrimEnd('\\', '/');
                            roots.Add(p);
                            string parent = Path.GetDirectoryName(p);
                            if (!string.IsNullOrEmpty(parent)) roots.Add(parent);
                        }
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

        // Accepts the AddOns folder itself, the WoW folder or the _forever_ folder.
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

        public static string FlavorRoot(string addOns) { return Path.GetDirectoryName(Path.GetDirectoryName(addOns)); }

        public static string InstalledGoldsmithVersion(string addOns)
        {
            try
            {
                string toc = Path.Combine(Path.Combine(addOns, "Goldsmith"), "Goldsmith.toc");
                if (!File.Exists(toc)) return null;
                var m = Regex.Match(File.ReadAllText(toc), @"##\s*Version:\s*([^\r\n]+)");
                return m.Success ? m.Groups[1].Value.Trim() : "?";
            }
            catch { return null; }
        }

        public class SaveInfo
        {
            public string Watch = "";
            public string Faction = "";
            public List<string> Files = new List<string>();
        }

        // Goldsmith saves which items matter to you when you log out.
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

        public static string WriteMarketAddon(string addOns)
        {
            string dir = Path.Combine(addOns, "Goldsmith_Market");
            Directory.CreateDirectory(dir);
            string iface = "16001";
            try
            {
                string gtoc = Path.Combine(Path.Combine(addOns, "Goldsmith"), "Goldsmith.toc");
                if (File.Exists(gtoc))
                {
                    var m = Regex.Match(File.ReadAllText(gtoc), @"##\s*Interface:\s*([0-9, ]+)");
                    if (m.Success) iface = m.Groups[1].Value.Trim();
                }
            }
            catch { }
            string toc = "## Interface: " + iface + "\r\n## Title: Goldsmith Market\r\n"
                + "## Notes: Market data from the Goldsmith Helper on your PC. Optional; Goldsmith works without it.\r\n"
                + "## Version: " + AppInfo.Version + "\r\n\r\nData.lua\r\n";
            File.WriteAllText(Path.Combine(dir, "Goldsmith_Market.toc"), toc, Encoding.ASCII);
            string data = Path.Combine(dir, "Data.lua");
            if (!File.Exists(data)) File.WriteAllText(data, "-- Waiting for the Goldsmith Helper's first update.\r\n", Encoding.ASCII);
            return data;
        }

        public static void RemoveMarketAddon(string addOns)
        {
            if (string.IsNullOrEmpty(addOns)) return;
            string dir = Path.Combine(addOns, "Goldsmith_Market");
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    public class Config
    {
        public Store S;
        public Config() { S = new Store(Paths.Config); }
        public bool IsSetUp { get { return S.Exists && AddOns != "" && House > 0 && (UsesFeed || (ClientId != "" && Secret.Unprotect(S.Str("clientSecret")) != "")); } }
        // "feed": the shared Goldsmith market feed, no key needed. "own": the player's own Blizzard key.
        public string Source { get { string v = S.Str("source", ""); return v == "own" ? "own" : "feed"; } set { S.Set("source", value); } }
        public bool UsesFeed { get { return Source == "feed"; } }
        public string FeedBase { get { string v = S.Str("feedBase", ""); return v != "" ? v.TrimEnd('/') + "/" : AppInfo.FeedBase; } }
        public string AddOns { get { return S.Str("addOns"); } set { S.Set("addOns", value); } }
        public string Region { get { return Regions.Check(S.Str("region", "us")); } set { S.Set("region", Regions.Check(value)); } }
        public string ClientId { get { return S.Str("clientId"); } set { S.Set("clientId", value); } }
        public string ClientSecret { get { return Secret.Unprotect(S.Str("clientSecret")); } set { S.Set("clientSecret", Secret.Protect(value)); } }
        public bool HasUndermine { get { return S.Str("undermineKey") != ""; } }
        public string UndermineKey { get { return Secret.Unprotect(S.Str("undermineKey")); } set { S.Set("undermineKey", Secret.Protect(value)); } }
        public string UndermineRealm { get { return S.Str("undermineRealm"); } set { S.Set("undermineRealm", value); } }
        public int House { get { return (int)S.Num("house"); } set { S.Set("house", (long)value); } }
        public int Ruleset { get { return (int)S.Num("ruleset", 2); } set { S.Set("ruleset", (long)value); } }
        public bool Alerts { get { return S.Bool("alerts", true); } set { S.Set("alerts", value); } }
        public bool Enabled { get { return S.Bool("enabled", true); } set { S.Set("enabled", value); } }
        public int Minutes { get { return (int)Math.Max(15, S.Num("minutes", 30)); } set { S.Set("minutes", (long)Math.Max(15, value)); } }
        public double DealDrop { get { return S.Dbl("dealDrop", 0.3); } }
        public bool HasSecret { get { return S.Str("clientSecret") != ""; } }
        public double SpikeRise { get { return S.Dbl("spikeRise", 0.3); } }
        public void Save() { S.Save(); }
    }

    public class UpdateSummary
    {
        public bool Changed;
        public string Text = "";
        public List<string> Alerts = new List<string>();
        public string AddonUpdated;
    }

    // One update: download, process, write Data.lua, back up, fill history.
    public class Updater
    {
        readonly IHttp http;
        public Updater(IHttp http) { this.http = http; }

        public UpdateSummary Run(Config cfg)
        {
            if (!cfg.IsSetUp) throw new HelperException("Not set up yet. Open Goldsmith Helper settings.");
            if (!Directory.Exists(cfg.AddOns)) throw new HelperException("The AddOns folder in settings no longer exists: " + cfg.AddOns);
            // A newer helper carries a newer Goldsmith: put it in the game folder on its own.
            string addon = null;
            try { addon = BundledAddon.UpdateIfOlder(cfg.AddOns); }
            catch (Exception ex) { Log.Write("Couldn't update the Goldsmith addon yet, will try again next update: " + ex.Message); }
            var result = cfg.UsesFeed ? RunFeed(cfg) : RunOwn(cfg);
            if (addon != null) { result.AddonUpdated = addon; result.Changed = true; }
            return result;
        }

        UpdateSummary RunOwn(Config cfg)
        {
            var sum = new UpdateSummary();
            var state = new Store(Paths.State);
            var engine = new Engine(Path.Combine(Paths.Houses, cfg.House.ToString(CultureInfo.InvariantCulture)));
            engine.DealDrop = cfg.DealDrop;
            engine.SpikeRise = cfg.SpikeRise;
            string dataLua = Game.WriteMarketAddon(cfg.AddOns);
            try { Backup(cfg, state); } catch (Exception ex) { Log.Write("Backup skipped: " + ex.Message); }

            var bz = new Blizzard(http);
            string token = bz.Token(cfg.ClientId, cfg.ClientSecret);
            DateTime? since = null;
            DateTime lm;
            if (DateTime.TryParse(state.Str("lastModified"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out lm)) since = DateTime.SpecifyKind(lm, DateTimeKind.Utc);
            string housePath = "/data/wow/ruleset/" + cfg.Ruleset + "/auctions/" + cfg.House;
            var house = bz.Get(token, cfg.Region, housePath, since);
            if (house.Status == 304) { sum.Text = "No new auction data from Blizzard yet."; Log.Write(sum.Text); state.Save(); return sum; }
            if (house.Status != 200) throw new HelperException("Blizzard answered HTTP " + house.Status + " for your auction house.");
            string hash;
            using (var md5 = MD5.Create()) hash = BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(house.Body)));
            if (hash == state.Str("lastHash")) { sum.Text = "No new auction data from Blizzard yet."; Log.Write(sum.Text); return sum; }

            var auctions = Engine.ParseAuctions(house.Body, false);
            var com = bz.Get(token, cfg.Region, housePath + "/commodities", null);
            if (com.Status == 200) auctions.AddRange(Engine.ParseAuctionsFrom(com.Body, null, true));
            else auctions.AddRange(Engine.ParseAuctionsFrom(house.Body, "commodities", true));

            DateTime snap = house.LastModified ?? DateTime.UtcNow;
            var save = Game.ReadGoldsmithSave(cfg.AddOns);
            var res = engine.Process(auctions, Unix(snap), Houses.Name(cfg.House), save.Watch, dataLua);
            sum.Changed = true;
            sum.Text = string.Format(CultureInfo.InvariantCulture, "{0:N0} listings, {1:N0} items written, {2}.", res.Auctions, res.Written,
                res.SalesCounted ? string.Format(CultureInfo.InvariantCulture, "{0:N0} items look sold since last time", res.SoldTotal) : "sales count starts next update");
            Log.Write(sum.Text);
            if (save.Watch == "") Log.Write("Goldsmith hasn't saved its watch list yet. Log out of the game once with Goldsmith " + AppInfo.AddonVersion + " or newer.");
            if (cfg.Alerts) sum.Alerts.AddRange(res.Alerts);
            foreach (var a in res.Alerts) Log.Write("Alert: " + a);

            try { Backfill(cfg, engine, save.Watch, Engine.CommodityIds(auctions)); }
            catch (Exception ex) { Log.Write("Undermine history skipped: " + ex.Message); }

            state.Set("lastHash", hash);
            state.Set("lastModified", snap.ToString("o", CultureInfo.InvariantCulture));
            state.Set("lastItems", (long)res.Written);
            state.Set("lastListings", (long)res.Auctions);
            state.Save();
            return sum;
        }

        // Shared feed: download this house's file, write Data.lua, alert on the player's own items.
        UpdateSummary RunFeed(Config cfg)
        {
            var sum = new UpdateSummary();
            var state = new Store(Paths.State);
            string dataLua = Game.WriteMarketAddon(cfg.AddOns);
            try { Backup(cfg, state); } catch (Exception ex) { Log.Write("Backup skipped: " + ex.Message); }

            var idx = http.Send("GET", cfg.FeedBase + "index.json", null, null, null);
            if (idx.Status == 404) throw new HelperException("The shared market feed isn't published yet, or is mid update. Trying again next time.");
            if (idx.Status != 200) throw new HelperException("The shared market feed answered HTTP " + idx.Status + ". Trying again next time.");
            FeedEntry entry = FeedEntry.Find(idx.Body, cfg.Region, cfg.House);
            if (entry == null) throw new HelperException("The shared market feed doesn't carry " + Houses.Name(cfg.House) + " (" + cfg.Region.ToUpperInvariant() + ") yet.");
            if (entry.T > 0 && entry.T == state.Num("feedT") && state.Num("feedHouse") == cfg.House && File.Exists(dataLua) && new FileInfo(dataLua).Length > 200)
            {
                DateTime at = DateTimeOffset.FromUnixTimeSeconds(entry.T).LocalDateTime;
                double hours = (DateTime.Now - at).TotalHours;
                sum.Text = hours >= 1.5
                    ? "Already up to date, but the shared feed hasn't refreshed since " + at.ToString("h:mm tt") + ". It normally refreshes every 30 minutes."
                    : "Already up to date. Newest snapshot is from " + at.ToString("h:mm tt") + ".";
                Log.Write(sum.Text);
                return sum;
            }
            var file = http.Send("GET", cfg.FeedBase + entry.File, null, null, null);
            if (file.Status != 200) throw new HelperException("The shared market feed answered HTTP " + file.Status + " for your auction house. Trying again next time.");
            FeedData feed;
            try { feed = Feed.Read(file.Raw); }
            catch (Exception ex) { throw new HelperException("The shared market feed file couldn't be read: " + ex.Message); }

            var save = Game.ReadGoldsmithSave(cfg.AddOns);
            var watch = Engine.ParseWatch(save.Watch);
            var hist = feed.Hist;
            if (watch.Count > 0)
            {
                var keep = new HashSet<string>();
                foreach (var w in watch) keep.Add(w.ItemId.ToString(CultureInfo.InvariantCulture));
                hist = feed.Hist.FindAll(h => { int t = h.IndexOf('\t'); return t > 0 && keep.Contains(h.Substring(0, t)); });
            }
            Engine.WriteLua(dataLua, feed.T, feed.House != "" ? feed.House : Houses.Name(cfg.House), feed.Lines, hist, feed.Sfx);
            string alertsPath = Path.Combine(Path.Combine(Paths.Houses, cfg.House.ToString(CultureInfo.InvariantCulture)), "alerts.tsv");
            var alerts = Engine.CheckAlerts(feed.Lines, save.Watch, alertsPath, feed.T, cfg.DealDrop, cfg.SpikeRise);
            sum.Changed = true;
            DateTime snap = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(feed.T);
            sum.Text = string.Format(CultureInfo.InvariantCulture, "Shared feed: {0:N0} items written, snapshot from {1:g}.", feed.Lines.Count, snap.ToLocalTime());
            Log.Write(sum.Text);
            if (save.Watch == "") Log.Write("Goldsmith hasn't saved its watch list yet. Log out of the game once with Goldsmith " + AppInfo.AddonVersion + " or newer.");
            if (cfg.Alerts) sum.Alerts.AddRange(alerts);
            foreach (var a in alerts) Log.Write("Alert: " + a);
            state.Set("feedT", feed.T);
            state.Set("feedHouse", (long)cfg.House);
            state.Set("lastModified", snap.ToString("o", CultureInfo.InvariantCulture));
            state.Set("lastItems", (long)feed.Lines.Count);
            state.Set("lastListings", entry.Listings);
            state.Save();
            return sum;
        }

        public static long Unix(DateTime d)
        {
            return (long)(d.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        // A copy of Goldsmith's saved data once a day, keeping two weeks.
        static void Backup(Config cfg, Store state)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (state.Str("lastBackup") == today) return;
            var save = Game.ReadGoldsmithSave(cfg.AddOns);
            if (save.Files.Count == 0) return;
            string dest = Path.Combine(Paths.Backups, today);
            foreach (var f in save.Files)
            {
                string account = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(f)));
                string d = Path.Combine(dest, account);
                Directory.CreateDirectory(d);
                File.Copy(f, Path.Combine(d, Path.GetFileName(f)), true);
            }
            var dirs = new List<string>(Directory.GetDirectories(Paths.Backups));
            dirs.Sort(StringComparer.Ordinal);
            for (int i = 0; i < dirs.Count - 14; i++) Directory.Delete(dirs[i], true);
            state.Set("lastBackup", today);
            Log.Write("Backed up Goldsmith's saved data to " + dest);
        }

        // Undermine's realm list: finds the Forever entry for your house. When it
        // can't tell, it saves the Forever names it saw so they can be checked.
        public string FindUndermineRealm(Config cfg, string key)
        {
            var r = http.Send("GET", "https://api.undermine.exchange/v1/static/realms.json", new Dictionary<string, string> { { "Authorization", "ApiKey " + key } }, null, null);
            if (r.Status != 200) { Log.Write("Undermine answered HTTP " + r.Status + " for its realm list. Check the Undermine key."); return null; }
            string[] words = Houses.Name(cfg.House).ToLowerInvariant().Split(' ');
            var hits = new List<string>();
            var all = new List<string>();
            foreach (Match m in Regex.Matches(r.Body, "\\{[^{}]*\"slug\"\\s*:\\s*\"([^\"]+)\"[^{}]*\\}"))
            {
                string blob = m.Value.ToLowerInvariant();
                string slug = m.Groups[1].Value;
                if (!blob.Contains("forever")) continue;
                if (!all.Contains(slug)) all.Add(slug);
                bool ok = true;
                foreach (var w in words) if (!blob.Contains(w)) ok = false;
                // "Alliance PVP" must not match "Alliance RP PVP".
                if (ok && Array.IndexOf(words, "rp") < 0 && Regex.IsMatch(blob, "\\brp\\b")) ok = false;
                if (ok && !hits.Contains(slug)) hits.Add(slug);
            }
            string list = Path.Combine(Paths.DataRoot, "undermine-realms.txt");
            File.WriteAllText(list, "Forever entries in Undermine's realm list:\r\n" + string.Join("\r\n", all.ToArray()) + "\r\n");
            if (hits.Count == 1) { Log.Write("Undermine realm: " + hits[0]); return hits[0]; }
            Log.Write("Couldn't match your auction house in Undermine's realm list, so older history is off for now. The names it saw are in " + list + " (no keys in it).");
            return null;
        }

        void Backfill(Config cfg, Engine engine, string watch, Dictionary<int, bool> commodityIds)
        {
            if (!cfg.HasUndermine) return;
            string key = cfg.UndermineKey;
            if (key == "") return;
            string realm = cfg.UndermineRealm;
            if (realm == "")
            {
                realm = FindUndermineRealm(cfg, key);
                if (realm == null) return;
                cfg.UndermineRealm = realm;
                cfg.Save();
            }
            string region = cfg.Region;
            // The realm name came from Undermine's list and goes into a web address with the key attached.
            if (realm != null && !Regex.IsMatch(realm, "^[A-Za-z0-9_-]{1,64}$")) { Log.Write("Undermine realm name looked wrong, so history was skipped."); return; }
            int spent = 0, done = 0;
            var head = new Dictionary<string, string> { { "Authorization", "ApiKey " + key } };
            foreach (var w in Engine.ParseWatch(watch))
            {
                if (spent >= 400) break; // well under Undermine's 3,000 points an hour
                string id = w.ItemId.ToString(CultureInfo.InvariantCulture);
                if (engine.UmFresh(id, 7)) continue;
                string url = commodityIds.ContainsKey(w.ItemId)
                    ? "https://api.undermine.exchange/v1/region/" + region + "/commodities/" + id + "/daily.json"
                    : "https://api.undermine.exchange/v1/realm/" + region + "/" + realm + "/items/" + id + "/daily.json";
                var r = http.Send("GET", url, head, null, null);
                spent += 3;
                if (r.Status == 200) { engine.SaveUndermineDaily(id, r.Body); done++; }
                else if (r.Status == 404) engine.SaveUndermineDaily(id, "{\"result\":[]}");
                else if (r.Status == 429) { Log.Write("Undermine asked to slow down; more history next update."); break; }
                else Log.Write("Undermine answered HTTP " + r.Status + " for item " + id);
            }
            if (done > 0) Log.Write("Undermine history added for " + done + " items.");
        }
    }
}
